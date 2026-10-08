using UnityEngine;

public sealed class ShotgunHitProbe : MonoBehaviour, IWeaponModule
{
    [SerializeField] private float _damageBonus = 5f;

    public int HitCount { get; private set; }
    public float DamageSum { get; private set; }

    public void ModifyDamage(ref float damage) => damage += _damageBonus;

    public void OnHit(in HitContext context)
    {
        HitCount++;
        DamageSum += context.DealtDamage;
    }

    public void ResetTracking()
    {
        HitCount = 0;
        DamageSum = 0f;
    }
}
