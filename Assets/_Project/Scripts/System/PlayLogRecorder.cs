using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// 検証用のプレイログ。参加者が<b>何で敵を倒しているか</b>（切断か銃か・どのモジュールか）を
/// ステージごとと1プレイ全体で CSV に残し、ゲームのどこに面白さを感じているかを後から集計できるようにする。
///
/// ★アプリ内部の保存領域（persistentDataPath/PlayLogs/）に書くだけで、ゲーム中には何も表示しない。
///   Excel でそのまま開けるよう BOM 付き UTF-8。
///     runs.csv   … 1プレイごとに1行。スタート・ゴールの時刻と、全体のキル数の内訳
///     stages.csv … 1ステージごとに1行。そのステージのスタート・ゴールの時刻と、キル数の内訳
///     kills.csv  … 1体倒すごとに1行（細かく追いたいとき用）
///   Quest : /sdcard/Android/data/com.MagicalYumeko.VRSlash3/files/PlayLogs（adb pull で取り出す）
///   Editor: C:\Users\(ユーザー名)\AppData\LocalLow\DefaultCompany\VR2026\PlayLogs
///
/// ★ステージの区切りは RunRecordStore（リザルト画面）と揃える。ゴール後の休息区間で倒した敵も
///   そのステージに数え、行を閉じるのは次のステージが始まったとき。ゴール時刻はゴールした瞬間のもの。
/// ★撃破の行は溜めておき、フェーズが変わったとき・アプリが中断したときにまとめて書く。
///   1体ごとにファイルを開くと、敵が密集した場面で書き込みが重なってフレームが落ちうるため。
/// ★記録の失敗でゲームを止めない。書けなければ警告だけ出す。
/// </summary>
public sealed class PlayLogRecorder : MonoBehaviour
{
    private const string FolderName = "PlayLogs";
    private const string RunsFileName = "runs.csv";
    private const string StagesFileName = "stages.csv";
    private const string KillsFileName = "kills.csv";

    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly DamageSource[] Sources = (DamageSource[])
        Enum.GetValues(typeof(DamageSource));

    private static readonly UTF8Encoding Utf8Bom = new UTF8Encoding(true);

    /// <summary>まだファイルに書いていない撃破の行。</summary>
    private readonly StringBuilder _pendingKills = new StringBuilder();

    private readonly KillTally _runKills = new KillTally();
    private readonly KillTally _stageKills = new KillTally();

    /// <summary>今のプレイの識別子（スタート時刻）。null ならプレイ中ではないので記録しない。</summary>
    private string _runId;

    private DateTime _runStartedAt;
    private float _runStartedTime;

    /// <summary>runs.csv に今のプレイを書き終えたか。二重に書かないため。</summary>
    private bool _runWritten;

    /// <summary>stages.csv にまだ書いていないステージがあるか。</summary>
    private bool _stageOpen;

    private int _stageId;
    private DateTime _stageStartedAt;
    private float _stageStartedTime;

    /// <summary>このステージのゴール時刻。まだゴールしていなければ null。</summary>
    private DateTime? _stageGoalAt;
    private float _stageGoalTime;

    private static string Folder => Path.Combine(Application.persistentDataPath, FolderName);

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        FlushKills();
    }

    /// <summary>★Quest はヘッドセットを外すと Pause に入り、そのまま終了されることがある。</summary>
    private void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            FlushKills();
        }
    }

    /// <summary>途中でアプリを閉じたときも、そこまでの分は残す。</summary>
    private void OnApplicationQuit()
    {
        CloseStage("Quit");
        WriteRun("Quit");
        FlushKills();
    }

    /// <summary>GameManager.ReportEnemyDefeated から転送される。</summary>
    public void ReportEnemyDefeated(in EnemyDefeatedInfo info)
    {
        if (_runId == null)
        {
            return; // Title や Sandbox で倒したものは数えない
        }

        string weapon = WeaponOf(in info);
        bool cut = info.KilledBy == DamageType.Sword; // EnemyHealth が切断するのと同じ条件

        // クリア・ゲームオーバーの後に倒した分は、集計（runs / stages）には入れない。
        if (!_runWritten)
        {
            _runKills.Add(weapon, cut, info.Source);
        }

        if (_stageOpen)
        {
            _stageKills.Add(weapon, cut, info.Source);
        }

        GameManager gm = GameManager.Instance;
        Transform player = PlayerRegistry.Player;
        Vector3 offset = player != null ? info.Position - player.position : Vector3.zero;
        offset.y = 0f;

        _pendingKills
            .Append(_runId)
            .Append(',')
            .Append(Clock(DateTime.Now))
            .Append(',')
            .Append(F(Time.time - _runStartedTime))
            .Append(',')
            .Append(gm != null ? gm.Phase.ToString() : "")
            .Append(',')
            .Append(gm != null ? gm.StageId : 0)
            .Append(',')
            .Append(info.WaveId)
            .Append(',')
            .Append(gm != null ? gm.Difficulty : 0)
            .Append(',')
            .Append(gm != null ? gm.Level : 0)
            .Append(',')
            .Append(weapon)
            .Append(',')
            .Append(info.Source)
            .Append(',')
            .Append(cut ? 1 : 0)
            .Append(',')
            .Append(player != null ? F(offset.magnitude) : "")
            .Append(',')
            .Append(F(info.AliveSeconds))
            .Append(',')
            .Append(gm != null ? gm.Combo : 0)
            .Append('\n');
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.InStage)
        {
            if (prev == GamePhase.Title)
            {
                BeginRun();
            }
            else
            {
                CloseStage("Goal"); // 休息区間を終えて次のステージへ
            }

            OpenStage();
        }
        else if (next == GamePhase.Intermission)
        {
            MarkGoal();
        }
        else if (next == GamePhase.Cleared)
        {
            MarkGoal();
            CloseStage("Goal");
            WriteRun("Cleared");
        }
        else if (next == GamePhase.GameOver)
        {
            CloseStage("GameOver");
            WriteRun("GameOver");
        }

        FlushKills();
    }

    private void BeginRun()
    {
        FlushKills();
        _runStartedAt = DateTime.Now;
        _runStartedTime = Time.time;
        _runId = _runStartedAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        _runWritten = false;
        _stageOpen = false;
        _runKills.Clear();
    }

    private void OpenStage()
    {
        if (_runId == null)
        {
            return;
        }

        GameManager gm = GameManager.Instance;
        _stageOpen = true;
        _stageId = gm != null ? gm.StageId : 0;
        _stageStartedAt = DateTime.Now;
        _stageStartedTime = Time.time;
        _stageGoalAt = null;
        _stageKills.Clear();
    }

    private void MarkGoal()
    {
        if (!_stageOpen || _stageGoalAt.HasValue)
        {
            return;
        }

        _stageGoalAt = DateTime.Now;
        _stageGoalTime = Time.time;
    }

    /// <summary>
    /// 今のステージを stages.csv に1行書く。
    /// result … Goal（ゴールした）/ GameOver / Quit（途中でアプリを閉じた）
    /// </summary>
    private void CloseStage(string result)
    {
        if (_runId == null || !_stageOpen)
        {
            return;
        }

        _stageOpen = false;

        // ゴールしていなければ、終わった時点までを所要時間にする。
        bool reachedGoal = _stageGoalAt.HasValue;
        float endTime = reachedGoal ? _stageGoalTime : Time.time;

        var header = new StringBuilder("run_id,stage,result,start_time,goal_time,stage_s");
        var row = new StringBuilder()
            .Append(_runId)
            .Append(',')
            .Append(_stageId)
            .Append(',')
            .Append(result)
            .Append(',')
            .Append(Clock(_stageStartedAt))
            .Append(',')
            .Append(reachedGoal ? Clock(_stageGoalAt.Value) : "")
            .Append(',')
            .Append(F(endTime - _stageStartedTime));

        _stageKills.AppendHeader(header);
        _stageKills.AppendValues(row);

        header.Append('\n');
        row.Append('\n');
        Append(StagesFileName, header.ToString(), row.ToString());
    }

    /// <summary>
    /// 今のプレイを runs.csv に1行書く。
    /// result … Cleared（最終ゴール）/ GameOver / Quit（途中でアプリを閉じた）
    /// </summary>
    private void WriteRun(string result)
    {
        if (_runId == null || _runWritten)
        {
            return;
        }

        _runWritten = true;
        GameManager gm = GameManager.Instance;
        DateTime endedAt = DateTime.Now;

        var header = new StringBuilder(
            "run_id,result,start_time,goal_time,end_time,play_s,stage,score,level"
        );
        var row = new StringBuilder()
            .Append(_runId)
            .Append(',')
            .Append(result)
            .Append(',')
            .Append(Clock(_runStartedAt))
            .Append(',')
            .Append(result == "Cleared" ? Clock(endedAt) : "")
            .Append(',')
            .Append(Clock(endedAt))
            .Append(',')
            .Append(F(Time.time - _runStartedTime))
            .Append(',')
            .Append(gm != null ? gm.StageId : 0)
            .Append(',')
            .Append(gm != null ? gm.Score : 0)
            .Append(',')
            .Append(gm != null ? gm.Level : 0);

        _runKills.AppendHeader(header);
        _runKills.AppendValues(row);

        header.Append(",modules\n");
        row.Append(',').Append(Quote(ModuleNames(gm))).Append('\n');

        Append(RunsFileName, header.ToString(), row.ToString());
    }

    private void FlushKills()
    {
        if (_pendingKills.Length == 0)
        {
            return;
        }

        Append(
            KillsFileName,
            "run_id,time,time_s,phase,stage,wave,difficulty,level,weapon,source,cut,distance_m,alive_s,combo\n",
            _pendingKills.ToString()
        );
        _pendingKills.Clear();
    }

    /// <summary>銃か剣か。内訳が分からない攻撃は DamageType の名前をそのまま使う。</summary>
    private static string WeaponOf(in EnemyDefeatedInfo info)
    {
        switch (info.Source)
        {
            case DamageSource.GunShot:
            case DamageSource.GunShotgun:
            case DamageSource.GunLaser:
            case DamageSource.GunHoming:
            case DamageSource.GunExplosive:
            case DamageSource.GunLightning:
                return "Gun";
            case DamageSource.SwordSlash:
            case DamageSource.SwordCharge:
            case DamageSource.SwordDoT:
            case DamageSource.SwordExplosion:
                return "Sword";
            default:
                return info.KilledBy.ToString();
        }
    }

    /// <summary>今付けているモジュールの displayName（取得順・"/" 区切り）。</summary>
    private static string ModuleNames(GameManager gm)
    {
        if (gm == null)
        {
            return "";
        }

        var names = new List<string>();
        foreach (UpgradeData upgrade in gm.AppliedUpgrades)
        {
            if (upgrade != null)
            {
                names.Add(upgrade.displayName);
            }
        }

        return string.Join("/", names);
    }

    /// <summary>ファイルが無ければ見出しを付けてから追記する。</summary>
    private static void Append(string fileName, string header, string lines)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, fileName);
            File.AppendAllText(path, File.Exists(path) ? lines : header + lines, Utf8Bom);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[PlayLogRecorder] {fileName} に書けませんでした: {e.Message}");
        }
    }

    private static string Clock(DateTime time)
    {
        return time.ToString(TimeFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>★端末の言語設定で小数点が "," にならないよう、必ず InvariantCulture で書く。</summary>
    private static string F(float value)
    {
        return value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>キル数の内訳。ステージ用と全体用で同じものを使う。</summary>
    private sealed class KillTally
    {
        private readonly int[] _bySource = new int[Sources.Length];
        private int _total;
        private int _sword;
        private int _gun;
        private int _cut;

        public void Add(string weapon, bool cut, DamageSource source)
        {
            _total++;
            if (weapon == "Sword")
            {
                _sword++;
            }
            else if (weapon == "Gun")
            {
                _gun++;
            }

            if (cut)
            {
                _cut++;
            }

            _bySource[(int)source]++;
        }

        public void Clear()
        {
            _total = 0;
            _sword = 0;
            _gun = 0;
            _cut = 0;
            Array.Clear(_bySource, 0, _bySource.Length);
        }

        /// <summary>★列の並びは AppendValues と必ず揃える。</summary>
        public void AppendHeader(StringBuilder header)
        {
            header.Append(",kills,sword_kills,gun_kills,cut_kills");
            foreach (DamageSource source in Sources)
            {
                header.Append(",kills_").Append(source);
            }
        }

        public void AppendValues(StringBuilder row)
        {
            row.Append(',')
                .Append(_total)
                .Append(',')
                .Append(_sword)
                .Append(',')
                .Append(_gun)
                .Append(',')
                .Append(_cut);
            foreach (DamageSource source in Sources)
            {
                row.Append(',').Append(_bySource[(int)source]);
            }
        }
    }
}
