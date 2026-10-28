using System.Collections.Generic;
using UnityEngine;

/// <summary>通常弾を残し、取得数に応じた爆発弾を _fireInterval 秒に1発追加する。</summary>
public sealed class ExplosionModule : MonoBehaviour, IWeaponModule
{
    [SerializeField]
    private Transform _firePoint;

    [Header("爆発弾")]
    [SerializeField, Min(0.01f)]
    private float _explosionRadius = 2f;

    [SerializeField, Min(0f)]
    private float _explosionDamage = 60f;

    [SerializeField, Min(0f)]
    private float _directDamage = 100f;

    [SerializeField, Min(0f)]
    private float _falloffThreshold = 1f;

    [SerializeField, Min(0f)]
    private float _projectileSpeed = 30f;

    [SerializeField, Min(0.01f)]
    private float _fuseSeconds = 1.5f;

    [SerializeField, Min(0f)]
    private float _stackDamageIncrement = 20f;

    [SerializeField, Min(0f)]
    private float _stackRadiusIncrement = 0.5f;

    [SerializeField]
    private GameObject _projectilePrefab;

    [Tooltip("爆発弾を撃つ間隔（秒）。通常弾は毎回撃つが、爆発弾はこの間隔でだけ足す")]
    [SerializeField, Min(0f)]
    private float _fireInterval = 1.5f;

    private int _stackCount = 1;
    private float _nextFireTime;

    public void OnStack(int stackCount) => _stackCount = Mathf.Max(1, stackCount);

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        // 間隔が空くまでは足さない。最初の1発（取得直後・久しぶりの射撃）はすぐ撃てる。
        if (Time.time < _nextFireTime)
            return;
        _nextFireTime = Time.time + _fireInterval;

        shots.Add(
            new ShotSpec
            {
                Kind = ShotKind.Explosive,
                Origin = _firePoint != null ? _firePoint.position : ctx.Origin,
                Direction = _firePoint != null ? _firePoint.forward : ctx.Direction,
                FirePoint = _firePoint,
                Damage =
                    Mathf.Max(0f, _explosionDamage)
                    + Mathf.Max(0, _stackCount - 1) * Mathf.Max(0f, _stackDamageIncrement),
                DirectDamage = Mathf.Max(0f, _directDamage),
                ExplosionRadius =
                    Mathf.Max(0.01f, _explosionRadius)
                    + Mathf.Max(0, _stackCount - 1) * Mathf.Max(0f, _stackRadiusIncrement),
                ExplosionFalloffThreshold = Mathf.Max(0f, _falloffThreshold),
                ProjectileSpeed = Mathf.Max(0f, _projectileSpeed),
                ProjectileFuseSeconds = Mathf.Max(0.01f, _fuseSeconds),
                ProjectilePrefab = _projectilePrefab,
                ReplacesBasic = false,
            }
        );
    }
}
