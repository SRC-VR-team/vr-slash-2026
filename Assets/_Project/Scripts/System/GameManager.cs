using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 他 Prefab から呼べる唯一の入口。<b>窓口だけ</b>で、判断と計算は各 System に委譲する。
/// ここに計算式を書くと神クラスになるので、中身は1〜2行の転送に保つこと。
///
/// Report* は「事実の報告」、Request* は「お願い」。
/// 報告する側は結果を知らない（敵はスコア計算式を知らない、UI は強化の効果を知らない）。
///
/// Script Execution Order は -100（GameManager.cs.meta の executionOrder）。
/// 他システムが Awake 中に Instance を触っても大丈夫なように、Instance = this; は Awake の1行目に書く。
/// </summary>
public sealed class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("子オブジェクトの各 System（同じ Prefab 内なのでドラッグでOK）")]
    [SerializeField]
    private ScoreSystem _scoreSystem;

    [SerializeField]
    private HpSystem _hpSystem;

    [SerializeField]
    private LevelSystem _levelSystem;

    [SerializeField]
    private UpgradeSystem _upgradeSystem;

    [SerializeField]
    private PhaseManager _phaseManager;

    [SerializeField]
    private WaveSystem _waveSystem;

    [SerializeField]
    private ComboSystem _comboSystem;

    [SerializeField]
    private DifficultySystem _difficultySystem;

    [SerializeField]
    private RunRecordStore _runRecordStore;

    [SerializeField]
    private PlayLogRecorder _playLogRecorder;

    // ===== 読み取り専用（pull）===== 実処理は各 System に委譲するだけ

    public int Score => _scoreSystem != null ? _scoreSystem.Score : 0;

    public int Exp => _levelSystem != null ? _levelSystem.Exp : 0;

    public int Level => _levelSystem != null ? _levelSystem.Level : 1;

    /// <summary>
    /// 次のレベルに必要な経験値（#53 のゲージ用）。
    /// ★OnExpChanged は (exp, next) を渡してくるが、購読前の初期描画では pull が要る。
    /// </summary>
    public int NextExpThreshold => _levelSystem != null ? _levelSystem.NextThreshold : 0;

    /// <summary>今のレベルの中での経験値の進み具合（0〜1）。ゲージはこれを使う。</summary>
    public float ExpProgress => _levelSystem != null ? _levelSystem.LevelProgress : 0f;

    /// <summary>未消費の強化選択回数。UI はこれが 0 になるまで選ばせる。</summary>
    public int PendingUpgradeChoices =>
        _levelSystem != null ? _levelSystem.PendingUpgradeChoices : 0;

    public float Hp => _hpSystem != null ? _hpSystem.Hp : 0f;

    public float MaxHp => _hpSystem != null ? _hpSystem.MaxHp : 0f;

    /// <summary>現在の難易度（1〜7・#64）。</summary>
    public int Difficulty => _difficultySystem != null ? _difficultySystem.Difficulty : 1;

    /// <summary>このセッションの撃破総数（スコアボード用・#191）。</summary>
    public int SessionDefeatedCount =>
        _difficultySystem != null ? _difficultySystem.SessionDefeatedCount : 0;

    /// <summary>適用済みの強化の取得順（スコアボード用・#191）。読むだけ。</summary>
    public IReadOnlyList<UpgradeData> AppliedUpgrades =>
        _upgradeSystem != null ? _upgradeSystem.Applied : Array.Empty<UpgradeData>();

    /// <summary>
    /// 直近のプレイ結果（リザルト画面用）。Cleared / GameOver に入った瞬間に取った記録で、
    /// Title に戻るまで残る。まだ無ければ null。
    /// </summary>
    public RunRecord LastRun => _runRecordStore != null ? _runRecordStore.LastRun : null;

    public int Combo => _comboSystem != null ? _comboSystem.Combo : 0;

    /// <summary>コンボによる倍率（1.0 or 1.2）。</summary>
    public float ScoreMultiplier => _comboSystem != null ? _comboSystem.Multiplier : 1f;

    /// <summary>
    /// 倍率が発動する閾値（50）。★この値を「超える」と発動する（#58）。
    /// UI が 50 を直書きすると、ComboSystem 側で調整したときに黙ってズレるのでここから取る。
    /// </summary>
    public int ComboThreshold => _comboSystem != null ? _comboSystem.Threshold : 0;

    public GamePhase Phase => _phaseManager != null ? _phaseManager.Phase : GamePhase.Title;

    /// <summary>現フェーズで船が経路の終端に着いて止まったか。</summary>
    public bool IsShipStopped => _phaseManager != null && _phaseManager.IsShipStopped;

    /// <summary>進行中のステージ。</summary>
    public int StageId => _phaseManager != null ? _phaseManager.StageId : 1;

    /// <summary>直近に発生したウェーブ。</summary>
    public int WaveId => _waveSystem != null ? _waveSystem.WaveId : 0;

    /// <summary>現在の残存数（UI・演出用）。</summary>
    public int AliveEnemies => _waveSystem != null ? _waveSystem.AliveEnemies : 0;

    // ===== 外部から呼べる入口（他 Prefab が触れるのはここだけ）=====

    /// <summary>Title UI → ゲーム開始。</summary>
    public void RequestStartGame()
    {
        if (_phaseManager != null)
        {
            _phaseManager.RequestStartGame();
        }
    }

    /// <summary>
    /// 【M1未実装・署名だけ確保】GameOver → 同ステージ再開。
    /// 足すときに変わるのは PhaseManager の遷移表の1行だけになるようにしてある。
    /// </summary>
    public void RequestContinue()
    {
        Debug.LogWarning("[GameManager] RequestContinue は M1 では未実装（署名だけ確保）。");
    }

    /// <summary>Enemy → 加点・加経験値。</summary>
    public void ReportEnemyDefeated(in EnemyDefeatedInfo info)
    {
        if (_scoreSystem != null)
        {
            _scoreSystem.Add(info.Score);
        }

        if (_levelSystem != null)
        {
            _levelSystem.AddExp(info.Exp, true);
        }

        if (_difficultySystem != null)
        {
            _difficultySystem.ReportEnemyDefeated(in info);
        }

        if (_waveSystem != null)
        {
            _waveSystem.ReportEnemyDefeated(in info);
        }

        if (_playLogRecorder != null)
        {
            _playLogRecorder.ReportEnemyDefeated(in info);
        }
    }

    /// <summary>Player武器 → 攻撃が当たった（コンボ加算）。命中したときだけ呼ぶ。</summary>
    public void ReportHitLanded(DamageType type)
    {
        if (_comboSystem != null)
        {
            _comboSystem.AddHit();
        }
    }

    /// <summary>Enemy → 何体湧いたか（撃破率の分母・#64）。</summary>
    public void ReportEnemiesSpawned(int count)
    {
        if (_difficultySystem != null)
        {
            _difficultySystem.ReportEnemiesSpawned(count);
        }

        if (_waveSystem != null)
        {
            _waveSystem.ReportEnemiesSpawned(count);
        }
    }

    /// <summary>Player被弾 → HP減算。無敵時間の判断は HpSystem が持つ。</summary>
    public void ReportPlayerDamaged(float amount)
    {
        if (_hpSystem != null)
        {
            _hpSystem.ApplyDamage(amount);
        }
    }

    /// <summary>Stage → 増援ラインを通過した。受けるのは WaveSystem。</summary>
    public void ReportWaveTriggerCrossed(int waveId)
    {
        if (_waveSystem != null)
        {
            _waveSystem.ReportTriggerCrossed(waveId);
        }
    }

    /// <summary>Stage → ゴール到達。進行の解釈は PhaseManager が行う。</summary>
    public void ReportGoalReached(int stageId, bool isFinalStage)
    {
        if (_phaseManager != null)
        {
            _phaseManager.ReportGoalReached(stageId, isFinalStage);
        }
    }

    /// <summary>Enemy → そのウェーブを全滅させた（加点用・進行には無関係）。</summary>
    public void ReportWaveCleared(int waveId)
    {
        if (_waveSystem != null)
        {
            _waveSystem.ReportWaveCleared(waveId);
        }
    }

    /// <summary>UI → 強化を確定。</summary>
    public void RequestUpgrade(UpgradeData data)
    {
        if (_upgradeSystem != null)
        {
            _upgradeSystem.Apply(data);
        }

        if (_levelSystem != null)
        {
            _levelSystem.ConsumeUpgradeChoice();
        }
    }

    /// <summary>
    /// UI → 今回は何も選ばない（#50）。
    /// スキップも1回分を消費する。消費しないと選択画面が終わらず進行が止まる。
    /// </summary>
    public void RequestSkipUpgrade()
    {
        if (_levelSystem != null)
        {
            _levelSystem.ConsumeUpgradeChoice();
        }
    }

    /// <summary>ドレインモジュール → HP回復（#51）。HP の実体は HpSystem。</summary>
    public void RequestHeal(float amount)
    {
        if (_hpSystem != null)
        {
            _hpSystem.Heal(amount);
        }
    }

    /// <summary>
    /// 船が経路の終端に着いて止まった（#40 → #47）。
    /// 休息区間を終える条件のひとつ。進むかどうかを決めるのは PhaseManager。
    /// </summary>
    public void ReportShipStopped()
    {
        if (_phaseManager != null)
        {
            _phaseManager.ReportShipStopped();
        }
    }

    public void RequestReturnToTitle()
    {
        if (_phaseManager == null)
            return;
        _phaseManager.RequestReturnToTitle();
    }

    // ===== SE（#85〜#88）=====
    // 受けるのは AudioManager の SePlayer（別 Prefab なので参照は持たず、イベントで渡す）。
    // 呼ぶ側は「何が・どこで起きたか」だけを伝え、どの音をどう鳴らすかは知らない。

    public static event Action<SeRequest> OnSeRequested;

    /// <summary>2D で鳴らす（UI・自分の被弾など、位置を持たない音）。</summary>
    public void RequestSe(SeId id)
    {
        OnSeRequested?.Invoke(SeRequest.OneShot2D(id));
    }

    /// <summary>その場所で 3D で鳴らす（着弾・爆発など）。</summary>
    public void RequestSe(SeId id, Vector3 position)
    {
        OnSeRequested?.Invoke(SeRequest.OneShotAt(id, position));
    }

    /// <summary>
    /// 止めるまで鳴らし続ける（レーザー・チャージ）。owner と id の組で識別するので、
    /// 止めるときも同じ owner を渡す。follow を渡すとその位置に付いていく。
    /// </summary>
    public void RequestSeLoop(SeId id, UnityEngine.Object owner, Transform follow)
    {
        OnSeRequested?.Invoke(SeRequest.LoopStart(id, owner, follow));
    }

    public void StopSeLoop(SeId id, UnityEngine.Object owner)
    {
        OnSeRequested?.Invoke(SeRequest.LoopStop(id, owner));
    }

    private void Awake()
    {
        Instance = this;

        // Sandbox で子を差し替えていても落ちないよう、未設定なら自分の中から拾う。
        if (_scoreSystem == null)
            _scoreSystem = GetComponentInChildren<ScoreSystem>(true);
        if (_hpSystem == null)
            _hpSystem = GetComponentInChildren<HpSystem>(true);
        if (_levelSystem == null)
            _levelSystem = GetComponentInChildren<LevelSystem>(true);
        if (_upgradeSystem == null)
            _upgradeSystem = GetComponentInChildren<UpgradeSystem>(true);
        if (_phaseManager == null)
            _phaseManager = GetComponentInChildren<PhaseManager>(true);
        if (_waveSystem == null)
            _waveSystem = GetComponentInChildren<WaveSystem>(true);
        if (_comboSystem == null)
            _comboSystem = GetComponentInChildren<ComboSystem>(true);
        if (_difficultySystem == null)
            _difficultySystem = GetComponentInChildren<DifficultySystem>(true);
        if (_runRecordStore == null)
            _runRecordStore = GetComponentInChildren<RunRecordStore>(true);
        if (_playLogRecorder == null)
            _playLogRecorder = GetComponentInChildren<PlayLogRecorder>(true);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}
