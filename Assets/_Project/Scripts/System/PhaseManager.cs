using System;
using UnityEngine;

/// <summary>
/// <b>唯一</b>フェーズ遷移を決める場所。他は OnPhaseChanged を購読するだけ。
///
/// 遷移表（この表以外の遷移を作らない）
///   現在          契機                                       次            呼ぶリセット
///   Title         RequestStartGame()                         InStage(1)    ResetSession()
///   InStage       ReportGoalReached(id, isFinal: false)      Intermission  −
///   InStage       ReportGoalReached(id, isFinal: true)       Cleared       −
///   InStage       HpSystem.OnPlayerDead                      GameOver      −
///   Intermission  強化選択完了（PendingUpgradeChoices == 0） InStage(次)   ResetStage()
///   GameOver      演出終了（秒数）                           Title         ResetSession()
///   Cleared       演出終了（秒数）                           Passthrough   −
///   Passthrough   終了操作                                   Title         ResetSession()
///
/// コンティニューを足すときに変わるのはこの表の1行だけ
/// （GameOver → InStage(現在のステージ)、ResetStage() のみ）。
///
/// §5.5 のとおり、他 Prefab の SetActive をここから呼ばない。
/// 各 Prefab の Responder が OnPhaseChanged を受けて自分の中身だけ切り替える。
/// </summary>
public sealed class PhaseManager : MonoBehaviour
{
    /// <summary>Cleared の尺（秒）。コード変更なしで調整できるようにする。</summary>
    [SerializeField]
    private float _clearedSeconds = 4f;

    /// <summary>GameOver 演出の尺（秒）。</summary>
    [SerializeField]
    private float _gameOverSeconds = 3f;

    [SerializeField]
    private LevelSystem _levelSystem;

    public static event Action<GamePhase, GamePhase> OnPhaseChanged;

    public GamePhase Phase { get; private set; } = GamePhase.Title;

    /// <summary>進行中のステージ。System 側にステージ番号のマジックナンバーは入れない。</summary>
    public int StageId { get; private set; } = 1;

    private float _phaseEnteredAt;

    /// <summary>Title → InStage(1)。</summary>
    public void RequestStartGame()
    {
        if (Phase != GamePhase.Title)
        {
            return;
        }

        StageId = 1;
        ResetSession();
        SetPhase(GamePhase.InStage);
    }

    /// <summary>
    /// Stage からのゴール到達報告を「進行」として解釈する。
    /// isFinalStage は Stage が持ってくる。ここで if (stageId == 2) と書いてはいけない。
    /// </summary>
    public void ReportGoalReached(int stageId, bool isFinalStage)
    {
        // 二重に呼ばれても2回遷移しない（トリガー側の _fired と二重防御）。
        if (Phase != GamePhase.InStage)
        {
            return;
        }

        StageId = stageId;
        SetPhase(isFinalStage ? GamePhase.Cleared : GamePhase.Intermission);
        TryFinishIntermission();
    }

    /// <summary>Intermission で強化選択が終わったら次のステージへ。</summary>
    public void NotifyUpgradeSelectionFinished()
    {
        if (Phase != GamePhase.Intermission)
        {
            return;
        }

        StageId++;
        ResetStage();
        SetPhase(GamePhase.InStage);
    }

    /// <summary>Passthrough の終了操作。</summary>
    public void RequestReturnToTitle()
    {
        if (Phase != GamePhase.Passthrough && Phase != GamePhase.GameOver)
        {
            return;
        }

        StageId = 1;
        ResetSession();
        SetPhase(GamePhase.Title);
    }

    private void OnEnable()
    {
        HpSystem.OnPlayerDead += HandlePlayerDead;
        LevelSystem.OnUpgradeChoicesChanged += HandleUpgradeChoicesChanged;
    }

    private void OnDisable()
    {
        HpSystem.OnPlayerDead -= HandlePlayerDead;
        LevelSystem.OnUpgradeChoicesChanged -= HandleUpgradeChoicesChanged;
    }

    private void Update()
    {
        // Cleared / GameOver は演出の尺が過ぎたら自動で次へ。
        if (Phase == GamePhase.Cleared && Time.time - _phaseEnteredAt >= _clearedSeconds)
        {
            SetPhase(GamePhase.Passthrough);
        }
        else if (Phase == GamePhase.GameOver && Time.time - _phaseEnteredAt >= _gameOverSeconds)
        {
            StageId = 1;
            ResetSession();
            SetPhase(GamePhase.Title);
        }
    }

    private void HandlePlayerDead()
    {
        if (Phase != GamePhase.InStage)
        {
            return;
        }

        SetPhase(GamePhase.GameOver);
    }

    private void HandleUpgradeChoicesChanged(int pending)
    {
        TryFinishIntermission();
    }

    private void TryFinishIntermission()
    {
        if (Phase != GamePhase.Intermission)
            return;
        if (_levelSystem == null)
            return;
        if (_levelSystem.PendingUpgradeChoices > 0)
            return;
        NotifyUpgradeSelectionFinished();
    }

    private void SetPhase(GamePhase next)
    {
        if (Phase == next)
        {
            return;
        }

        GamePhase prev = Phase;
        Phase = next;
        _phaseEnteredAt = Time.time;
        OnPhaseChanged?.Invoke(prev, next);
    }

    /// <summary>
    /// GameSystem 配下の各 System だけを巻き戻す。
    /// <b>他 Prefab をリセットしに行かない。</b>各 Prefab のオーナーが OnPhaseChanged を受けて、
    /// 自分の中身だけを戻す（§5.6）。
    /// </summary>
    private void ResetStage()
    {
        foreach (var target in CollectResettables())
        {
            target.ResetStage();
        }
    }

    /// <summary>ResetSession は必ず ResetStage を内側に含む（実装は各 System 側）。</summary>
    private void ResetSession()
    {
        foreach (var target in CollectResettables())
        {
            target.ResetSession();
        }
    }

    private IGameStateResettable[] CollectResettables()
    {
        Transform root = transform.parent != null ? transform.parent : transform;
        return root.GetComponentsInChildren<IGameStateResettable>(true);
    }
}
