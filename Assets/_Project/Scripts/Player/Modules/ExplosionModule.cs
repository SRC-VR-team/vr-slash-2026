using System.Collections.Generic;
using UnityEngine;

/// <summary>通常弾を残し、取得数に比例したダメージの爆発弾を1発追加する。</summary>
public sealed class ExplosionModule : MonoBehaviour, IWeaponModule
{
    [SerializeField, Min(0.01f)] private float _explosionRadius = 1.5f;
    [SerializeField, Min(0f)] private float _damageMultiplier = 1f;
    [SerializeField] private GameObject _effectPrefab;

    private int _stackCount = 1;

    public void OnStack(int stackCount) => _stackCount = Mathf.Max(1, stackCount);

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        shots.Add(new ShotSpec
        {
            Kind = ShotKind.Explosive,
            Origin = ctx.Origin,
            Direction = ctx.Direction,
            Damage = ctx.BaseDamage * Mathf.Max(0f, _damageMultiplier) * _stackCount,
            ExplosionRadius = Mathf.Max(0.01f, _explosionRadius),
            ExplosionEffectPrefab = _effectPrefab,
            ReplacesBasic = false,
        });
    }
}
