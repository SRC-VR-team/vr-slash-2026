using System;
using Unity.VisualScripting;
using UnityEngine;

/// <summary>
/// 経験値とレベル、そして「未消費の強化選択回数」を持つ。
/// PendingUpgradeChoices を状態として持つのが要点。UI 側でイベント回数を数えると、
/// UI が非アクティブだった間のイベントを取りこぼす。
/// </summary>
public sealed class LevelSystem : MonoBehaviour, IGameStateResettable
{
    [SerializeField]
    private int[] _thresholds = { 100, 250, 500 };

    /// <summary>ゴール到達時のボーナス Exp（＝ステージ生存でレベルアップ）。</summary>
    [SerializeField]
    private int _stageClearBonusExp = 50;

    [SerializeField]
    private PhaseManager _phaseManager;

    public static event Action<int, int> OnExpChanged;

    public static event Action<int> OnLevelUp;

    /// <summary>未消費の強化選択回数が変化した。PhaseManager #47 と UI #50 が購読する。</summary>
    public static event Action<int> OnUpgradeChoicesChanged;

    public int Exp { get; private set; }

    public int Level { get; private set; } = 1;

    public int PendingUpgradeChoices { get; private set; }

    /// <summary>次のレベルまでの閾値。最大レベルなら現在値を返す。</summary>
    public int NextThreshold => Level - 1 < _thresholds.Length ? _thresholds[Level - 1] : Exp;

    /// <summary>
    /// Exp を加算する。<paramref name="isEnemyDefeated"/> が true（＝敵撃破由来）のときだけ、
    /// InStage 以外で弾く（#55）。クリアボーナスは Intermission に入った瞬間に入るので false で呼ぶこと。
    /// PhaseManager が居ない Sandbox では通す（フェーズが分からないだけで、止める理由が無いため）。
    /// </summary>
    public void AddExp(int amount, bool isEnemyDefeated)
    {
        if (isEnemyDefeated && _phaseManager != null && _phaseManager.Phase != GamePhase.InStage)
        {
            return;
        }

        if (amount <= 0)
        {
            return;
        }

        Exp += amount;
        OnExpChanged?.Invoke(Exp, NextThreshold);

        while (Level - 1 < _thresholds.Length && Exp >= _thresholds[Level - 1])
        {
            Level++;
            SetUpgradeChoices(PendingUpgradeChoices + 1);
            OnLevelUp?.Invoke(Level);
        }
    }

    /// <summary>
    /// ゴール到達時のボーナス。<b>撃破由来ではない</b>ので false で呼ぶ。
    /// true にすると、Intermission に入った瞬間に加算されるためガードに弾かれて毎回消える。
    /// </summary>
    public void AddStageClearBonus()
    {
        AddExp(_stageClearBonusExp, false);
    }

    /// <summary>
    /// 強化を1回ぶん消費する。<b>RequestUpgrade と RequestSkipUpgrade の両方から呼ぶこと。</b>
    /// 片方だけだと選択画面が閉じず、Intermission → InStage の条件が満たされない。
    /// </summary>
    public void ConsumeUpgradeChoice()
    {
        SetUpgradeChoices(PendingUpgradeChoices - 1);
    }

    public void ResetStage() { }

    public void ResetSession()
    {
        Exp = 0;
        Level = 1;
        SetUpgradeChoices(0);
        OnExpChanged?.Invoke(Exp, NextThreshold);
    }

    // ゴール到達＝ステージ生存なので、Intermission / Cleared に入った瞬間にボーナスを入れる。
    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (
            prev == GamePhase.InStage
            && (next == GamePhase.Intermission || next == GamePhase.Cleared)
        )
        {
            Debug.Log("ステージクリアによる経験値が入ります。");
            AddStageClearBonus();
        }
    }

    private void Awake()
    {
        if (_phaseManager == null)
        {
            _phaseManager =
                GetComponentInParent<GameManager>() != null
                    ? GetComponentInParent<GameManager>().GetComponentInChildren<PhaseManager>(true)
                    : null;
        }
    }

    /// <summary>
    /// PendingUpgradeChoices を書き換える<b>唯一の場所</b>。
    /// 増やす・減らす・ゼロに戻すのすべてがここを通るので、
    /// 「値が変わったのにイベントが飛ばない」が構造的に起こらない。
    /// このクラスの中でも PendingUpgradeChoices への直接代入・++ ・-- はしないこと。
    /// </summary>
    private void SetUpgradeChoices(int value)
    {
        int clamped = Mathf.Max(0, value);
        if (PendingUpgradeChoices == clamped)
        {
            return;
        }

        PendingUpgradeChoices = clamped;
        OnUpgradeChoicesChanged?.Invoke(PendingUpgradeChoices);
    }
}
