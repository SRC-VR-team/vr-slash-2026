using UnityEngine;

/// <summary>剣で命中した相手から、確率で最大HP比率ぶん回復する。</summary>
public sealed class DrainModule : MonoBehaviour, IWeaponModule
{
    public static event System.Action<float> Activated;

    [Header("ドレイン")]
    [SerializeField, Range(0f, 1f)]
    private float _activationChance = 0.3f;

    [SerializeField, Range(0f, 1f)]
    private float _maxHpHealRatio = 0.05f;

    public void OnHit(in HitContext ctx)
    {
        if (ctx.Weapon != WeaponKind.Sword ||
            ctx.Target == null ||
            !ctx.Target.BuildsCombo)
            return;

        float activationChance = Mathf.Clamp01(_activationChance);
        if (activationChance <= 0f || Random.value >= activationChance)
            return;

        GameManager gameManager = GameManager.Instance;
        if (gameManager == null)
            return;

        float amount = Mathf.Max(0f, gameManager.MaxHp)
            * Mathf.Clamp01(_maxHpHealRatio);
        if (amount > 0f)
        {
            gameManager.RequestHeal(amount);
            Activated?.Invoke(amount);
        }
    }
}
