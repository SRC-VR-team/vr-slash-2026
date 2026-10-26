using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>1プレイ（Title から最終ステージクリアまで）の結果。</summary>
[Serializable]
public sealed class RunRecord
{
    public string recordedAtUtc;
    public bool cleared;
    public int score;
    public int kills;

    /// <summary>ステージごとの記録（ステージ1から順）。リザルト画面のカードに出す。</summary>
    public StageRecord[] stages;

    public string[] modules;
}

/// <summary>1ステージ分の記録。★JsonUtility は配列の配列を保存できないので、クラスで包む。</summary>
[Serializable]
public sealed class StageRecord
{
    /// <summary>撃破数。ゴール後の休息区間で倒した分も含む。</summary>
    public int kills;

    /// <summary>
    /// そのステージを戦ったときに付けていたモジュール（displayName）。
    /// ★ステージ開始時点で適用済みの物。休息区間で選んだモジュールが効くのは次のステージから。
    /// </summary>
    public string[] modules;
}

[Serializable]
public sealed class RunRecordFile
{
    public List<RunRecord> records = new List<RunRecord>();
}

/// <summary>
/// 最終ステージクリア時点のプレイ結果を保存し、直近の1件を読み取り専用で公開する（#191）。
/// 保存先は persistentDataPath のJSON（Git管理外）。並べ替えは表示側（#193）の仕事。
/// スナップショットは Cleared へ入った瞬間に取る。リセットはその後（Title へ戻るとき）に走る。
/// </summary>
public sealed class RunRecordStore : MonoBehaviour, IGameStateResettable
{
    private const string FileName = "scoreboard.json";

    public RunRecord LastRun { get; private set; }

    /// <summary>終わったステージの記録（ステージ1から順）。</summary>
    private readonly List<StageRecord> _stages = new List<StageRecord>();

    /// <summary>戦っている最中のステージ。終わったら撃破数を書いて _stages に移す。</summary>
    private StageRecord _currentStage;

    /// <summary>今のステージが始まった時点の撃破総数。ステージの撃破数はここからの差で出す。</summary>
    private int _killsAtStageStart;

    private static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        Debug.Log($"[RunRecordStore][DIAG] subscribed. path={FilePath}");
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>ステージ単位では消さない。直近の結果はタイトルへ戻るまで残す。</summary>
    public void ResetStage() { }

    public void ResetSession()
    {
        LastRun = null;
        _stages.Clear();
        _currentStage = null;
        _killsAtStageStart = 0;
    }

    /// <summary>保存済みの全プレイ。読めないときは空（表示側は何も描かない）。</summary>
    public static IReadOnlyList<RunRecord> ReadAll()
    {
        RunRecordFile file = Load();
        return file != null ? file.records : new List<RunRecord>();
    }

    /// <summary>
    /// ★ステージの区切りは「次のステージが始まったとき」にする。ゴール後の休息区間で
    ///   倒した敵も、そのステージの撃破数に入れるため（StageId が進むのも同じ時点）。
    /// </summary>
    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.InStage)
        {
            if (prev == GamePhase.Intermission)
            {
                CloseStage();
            }

            OpenStage();
        }
        else if (next == GamePhase.Cleared)
        {
            CloseStage();
            Record(cleared: true);
        }
        else if (next == GamePhase.GameOver)
        {
            CloseStage();
            Record(cleared: false);
        }
    }

    private void OpenStage()
    {
        _killsAtStageStart = CurrentKills();
        _currentStage = new StageRecord { modules = AppliedModuleNames(GameManager.Instance) };
    }

    private void CloseStage()
    {
        if (_currentStage == null)
        {
            return;
        }

        _currentStage.kills = CurrentKills() - _killsAtStageStart;
        _stages.Add(_currentStage);
        _currentStage = null;
    }

    /// <summary>今付けているモジュールの displayName（取得順）。</summary>
    private static string[] AppliedModuleNames(GameManager gm)
    {
        if (gm == null)
        {
            return Array.Empty<string>();
        }

        var modules = new List<string>();
        foreach (UpgradeData upgrade in gm.AppliedUpgrades)
        {
            if (upgrade != null)
            {
                modules.Add(upgrade.displayName);
            }
        }

        return modules.ToArray();
    }

    private static int CurrentKills()
    {
        return GameManager.Instance != null ? GameManager.Instance.SessionDefeatedCount : 0;
    }

    private void Record(bool cleared)
    {
        Debug.Log(
            $"[RunRecordStore][DIAG] Record cleared={cleared} gm={(GameManager.Instance != null)}"
        );
        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return;
        }

        LastRun = new RunRecord
        {
            recordedAtUtc = DateTime.UtcNow.ToString("o"),
            cleared = cleared,
            score = gm.Score,
            kills = gm.SessionDefeatedCount,
            stages = _stages.ToArray(),
            modules = AppliedModuleNames(gm),
        };

        // 既存ファイルが読めないときは上書きせず、警告だけ出す（過去の記録を消さないため）。
        RunRecordFile file = Load();
        if (file == null)
        {
            Debug.LogWarning($"[RunRecordStore] {FilePath} が読めないため保存をスキップしました。");
            return;
        }

        file.records.Add(LastRun);
        File.WriteAllText(FilePath, JsonUtility.ToJson(file, prettyPrint: true));
    }

    /// <summary>ファイルが無ければ空、読めなければ null を返す。</summary>
    private static RunRecordFile Load()
    {
        if (!File.Exists(FilePath))
        {
            return new RunRecordFile();
        }

        try
        {
            return JsonUtility.FromJson<RunRecordFile>(File.ReadAllText(FilePath))
                ?? new RunRecordFile();
        }
        catch (Exception e)
        {
            Debug.LogError($"[RunRecordStore] 読み込み失敗: {e.Message}");
            return null;
        }
    }
}
