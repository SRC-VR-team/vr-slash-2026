using System;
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

    public static event Action<int, int> OnExpChanged;

    public static event Action<int> OnLevelUp;

    public int Exp { get; private set; }

    public int Level { get; private set; } = 1;

    public int PendingUpgradeChoices { get; private set; }

    /// <summary>次のレベルまでの閾値。最大レベルなら現在値を返す。</summary>
    public int NextThreshold => Level - 1 < _thresholds.Length ? _thresholds[Level - 1] : Exp;

    public void AddExp(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        Exp += amount;
        OnExpChanged?.Invoke(Exp, NextThreshold);

        while (Level - 1 < _thresholds.Length && Exp >= _thresholds[Level - 1])
        {
            Level++;
            PendingUpgradeChoices++;
            OnLevelUp?.Invoke(Level);
        }
    }

    /// <summary>ゴール到達時のボーナス。</summary>
    public void AddStageClearBonus()
    {
        AddExp(_stageClearBonusExp);
    }

    /// <summary>
    /// 強化を1回ぶん消費する。<b>RequestUpgrade と RequestSkipUpgrade の両方から呼ぶこと。</b>
    /// 片方だけだと選択画面が閉じず、Intermission → InStage の条件が満たされない。
    /// </summary>
    public void ConsumeUpgradeChoice()
    {
        PendingUpgradeChoices = Mathf.Max(0, PendingUpgradeChoices - 1);
    }

    public void ResetStage() { }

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
            AddStageClearBonus();
        }
    }

    public void ResetSession()
    {
        Exp = 0;
        Level = 1;
        PendingUpgradeChoices = 0;
        OnExpChanged?.Invoke(Exp, NextThreshold);
    }
}
