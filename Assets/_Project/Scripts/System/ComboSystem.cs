using System;
using UnityEngine;

/// <summary>
/// コンボ。攻撃が当たるたびに +1、50 を<b>超える</b>とスコアが 1.2 倍。被弾で 0 に戻る。
/// 「速く倒したいが、囲まれて被弾すると積み上げが消える」という形で、累積する敵とスコアを直結させる。
/// </summary>
public sealed class ComboSystem : MonoBehaviour, IGameStateResettable
{
    /// <summary>この値を「超える」と倍率が発動する（combo &gt; 50）。>= と迷うので先に確定させた。</summary>
    [SerializeField]
    private int _threshold = 50;

    [SerializeField]
    private float _multiplier = 1.2f;

    public static event Action<int, float> OnComboChanged;

    public static event Action<int> OnComboBroken;

    public int Combo { get; private set; }

    public float Multiplier => Combo > _threshold ? _multiplier : 1f;

    public int Threshold => _threshold;

    /// <summary>命中1回につき +1。呼ぶのは武器（#38 #39）で、敵側からは呼ばない。</summary>
    public void AddHit()
    {
        Combo++;
        OnComboChanged?.Invoke(Combo, Multiplier);
    }

    /// <summary>ステージをまたいで 1.2 倍を持ち越さないよう、ステージ開始時に 0 に戻す。</summary>
    public void ResetStage()
    {
        Combo = 0;
        OnComboChanged?.Invoke(0, Multiplier);
    }

    public void ResetSession()
    {
        ResetStage();
    }

    // 購読は OnEnable、解除は OnDisable で必ず対にする。
    // 二重購読すると1回の被弾で OnComboBroken が2回飛ぶ。
    private void OnEnable()
    {
        HpSystem.OnDamageApplied += Break;
    }

    private void OnDisable()
    {
        HpSystem.OnDamageApplied -= Break;
    }

    /// <summary>
    /// ReportPlayerDamaged を直接見ると無敵時間で無効化された攻撃でもコンボが切れる。
    /// 「実際に HP が減ったとき」だけ切るため、判断を持っている HpSystem のイベントを使う。
    /// </summary>
    private void Break(float amount)
    {
        if (Combo == 0)
        {
            return;
        }

        int lost = Combo;
        Combo = 0;
        OnComboBroken?.Invoke(lost);
        OnComboChanged?.Invoke(0, Multiplier);
    }
}
