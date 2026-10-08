using UnityEngine;

/// <summary>現在のHPが閾値以下のとき、剣のダメージに固定倍率を掛ける。</summary>
public sealed class RevengeModule : MonoBehaviour, IWeaponModule, IEnhancedSlashSource
{
    [Header("リベンジ")]
    [SerializeField, Range(0f, 1f)]
    private float _hpThresholdRatio = 0.3f;

    [SerializeField, Min(1f)]
    private float _damageMultiplier = 1.5f;

    public bool UsesEnhancedSlash { get; private set; }

    public void ModifyDamage(ref float damage)
    {
        if (!IsLowHp())
            return;
        if (float.IsNaN(_damageMultiplier) || float.IsInfinity(_damageMultiplier))
            return;

        damage *= Mathf.Max(1f, _damageMultiplier);
    }

    public void OnSwing(in FireContext ctx)
    {
        // ダメージと同じ振り開始時点で見た目を固定する。振り途中の回復では切り替えない。
        UsesEnhancedSlash = IsLowHp();
    }

    public void OnStack(int stackCount)
    {
        // #164 の明示決定：重複取得による効果の追加は今回は実装しない。
    }

    private bool IsLowHp()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null)
            return false;

        float maxHp = manager.MaxHp;
        if (maxHp <= 0f || float.IsNaN(maxHp) || float.IsInfinity(maxHp))
            return false;

        return manager.Hp <= maxHp * Mathf.Clamp01(_hpThresholdRatio);
    }
}
