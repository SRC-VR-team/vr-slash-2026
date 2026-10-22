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
///   Cleared       船が止まった＋余韻（秒数）                 Passthrough   −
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
    [Header("クリア後：船が止まってから Passthrough へ移るまでの余韻（秒）")]
    [Tooltip("最終ステージはゴールの先も道が続くので、秒数ではなく「船が終端で止まった」で進める")]
    [SerializeField]
    private float _clearedDwellSeconds = 1.5f;

    [Header("クリア後：船の停止報告が来なかったときに Passthrough へ進める上限（秒）")]
    [Tooltip(
        "経路が無い Sandbox などで Cleared に閉じ込められないための保険。ゴールの先の道より長くしておく"
    )]
    [SerializeField]
    private float _clearedMaxWaitSeconds = 60f;

    /// <summary>GameOver 演出の尺（秒）。</summary>
    [SerializeField]
    private float _gameOverSeconds = 3f;

    [SerializeField]
    private LevelSystem _levelSystem;

    public static event Action<GamePhase, GamePhase> OnPhaseChanged;

    /// <summary>
    /// 現フェーズで船が止まった（1フェーズにつき1回）。
    /// 強化パネルは止まるまで開かない。動いている間に開くと遠くで開閉演出が終わってしまう（#187）。
    /// </summary>
    public static event Action OnShipStopped;

    public GamePhase Phase { get; private set; } = GamePhase.Title;

    /// <summary>進行中のステージ。System 側にステージ番号のマジックナンバーは入れない。</summary>
    public int StageId { get; private set; } = 1;

    private float _phaseEnteredAt;

    [Header("休息区間：船が止まってから次のステージへ移るまでの余韻（秒）")]
    [SerializeField]
    private float _intermissionDwellSeconds = 2f;

    [Header("船の停止報告が来なかったときに先へ進める上限（秒）")]
    [Tooltip("経路が無い Sandbox などで Intermission に閉じ込められないための保険")]
    [SerializeField]
    private float _intermissionMaxWaitSeconds = 15f;

    /// <summary>船が経路の終端に着いたか。フェーズが変わるたびに false に戻す。</summary>
    private bool _shipStopped;

    /// <summary>船が止まった時刻。クリア後の余韻は「止まってから」数える。</summary>
    private float _shipStoppedAt;

    /// <summary>現フェーズで船が止まったか。フェーズが変わると false に戻る。</summary>
    public bool IsShipStopped => _shipStopped;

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

        // ★ここでは判定しない。ゴール到達の時点で船はまだ休息区間に入る途中で、
        //   減速も終わっていない。強化が0回のときに即座に次のステージへ飛ばされて
        //   「ゴールした瞬間に次の入り口に連れて行かれる」のはこれが原因だった。
        //   進むかどうかは「船が止まった」＋「余韻」＋「強化選択が終わった」で決める。
    }

    /// <summary>
    /// 船が経路の終端に着いて止まった（#40 が報告する）。
    /// ★窓口は事実を受け取るだけで、進むかどうかの判断はこのクラスが持つ。
    /// </summary>
    public void ReportShipStopped()
    {
        bool first = !_shipStopped;
        if (first)
        {
            _shipStoppedAt = Time.time;
        }

        _shipStopped = true;
        if (first)
        {
            OnShipStopped?.Invoke();
        }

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
        // Cleared は船が止まってから、GameOver は演出の尺が過ぎたら自動で次へ。
        if (Phase == GamePhase.Cleared)
        {
            TryFinishCleared();
        }
        else if (Phase == GamePhase.GameOver && Time.time - _phaseEnteredAt >= _gameOverSeconds)
        {
            StageId = 1;
            ResetSession();
            SetPhase(GamePhase.Title);
        }
        else if (Phase == GamePhase.Intermission)
        {
            // 余韻の経過はイベントでは伝わらないので、ここで見る。
            TryFinishIntermission();
        }
    }

    /// <summary>
    /// クリア後に Passthrough へ進めるか。★船が経路の終端で止まり、余韻の秒数が過ぎて初めて進む。
    ///
    /// 最終ステージはゴール（敵の湧く区間の終わり）の先にも道が続く。秒数で合わせると、
    /// 道の長さや走破時間を変えるたびにずれるので、休息区間と同じく「船が止まった」を待つ。
    /// </summary>
    private void TryFinishCleared()
    {
        // ★保険：経路が無い Sandbox などで船の停止報告が来なくても、いつかは進める。
        if (Time.time - _phaseEnteredAt >= _clearedMaxWaitSeconds)
        {
            Debug.LogWarning(
                "[PhaseManager] クリア後に船の停止報告が来ないまま上限に達したので Passthrough へ進みます。"
                    + " ShipPath が登録されているか確認してください。",
                this
            );
            SetPhase(GamePhase.Passthrough);
            return;
        }

        if (!_shipStopped)
            return;
        if (Time.time - _shipStoppedAt < _clearedDwellSeconds)
            return;

        SetPhase(GamePhase.Passthrough);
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

    /// <summary>
    /// 休息区間を終えて次のステージへ進めるか。★3つ揃って初めて進む。
    ///   ①強化の選択が済んでいる（残り 0）
    ///   ②船が止まっている
    ///   ③止まってから余韻の秒数が過ぎた
    ///
    /// 呼ばれるのは「強化回数が変わったとき」「船が止まったとき」「Update（余韻の経過）」の3経路。
    /// 判定をここ1箇所に集めているので、どこから来ても同じ条件で決まる。
    /// </summary>
    private void TryFinishIntermission()
    {
        if (Phase != GamePhase.Intermission)
            return;
        if (_levelSystem == null)
            return;
        float waited = Time.time - _phaseEnteredAt;

        // ★保険：強化が残っていても、停止報告が来ないまま上限に達したら止まったものとして扱う。
        //   強化パネルは停止を待って開くので、これが無いと Sandbox で選択画面が永久に出ない。
        if (_levelSystem.PendingUpgradeChoices > 0)
        {
            if (!_shipStopped && waited >= _intermissionMaxWaitSeconds)
            {
                Debug.LogWarning(
                    "[PhaseManager] 船の停止報告が来ないまま上限に達したので強化選択を始めます。"
                        + " ShipPath が登録されているか確認してください。",
                    this
                );
                ReportShipStopped();
            }

            return;
        }

        // ★保険：経路が無い Sandbox などで船の停止報告が来なくても、いつかは進める。
        //   これが無いと Intermission から抜けられなくなる。
        if (waited >= _intermissionMaxWaitSeconds)
        {
            Debug.LogWarning(
                "[PhaseManager] 船の停止報告が来ないまま上限に達したので次へ進みます。"
                    + " ShipPath が登録されているか確認してください。",
                this
            );
            NotifyUpgradeSelectionFinished();
            return;
        }

        if (!_shipStopped)
            return;
        if (waited < _intermissionDwellSeconds)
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

        // ★フェーズが変わったら「船が止まっている」は必ず作り直す。
        //   前のステージの停止報告を持ち越すと、次の休息区間が余韻だけで抜けてしまう。
        _shipStopped = false;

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
