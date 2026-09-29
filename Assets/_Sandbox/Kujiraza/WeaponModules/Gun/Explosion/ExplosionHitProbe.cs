using UnityEngine;

/// <summary>Sandbox検証時だけ、UpgradeSystem経由で装着する命中通知の観測器。</summary>
public sealed class ExplosionHitProbe : MonoBehaviour, IWeaponModule
{
    public int HitCount { get; private set; }
    public float DamageSum { get; private set; }

    public void OnHit(in HitContext ctx)
    {
        HitCount++;
        DamageSum += ctx.DealtDamage;
    }

    public void ResetTracking()
    {
        HitCount = 0;
        DamageSum = 0f;
    }
}
