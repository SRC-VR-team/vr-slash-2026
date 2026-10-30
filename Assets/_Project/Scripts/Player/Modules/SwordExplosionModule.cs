using System.Collections.Generic;
using UnityEngine;

public sealed class SwordExplosionModule : MonoBehaviour, IWeaponModule, IWeaponBaseDamageOverride
{
    public static event System.Action<Vector3, float> Exploded;

    [Header("剣の爆発")]
    [SerializeField, Min(0f)]
    private float _cooldownSeconds = 3f;

    [SerializeField, Min(0f)]
    private float _directDamage = 120f;

    [SerializeField, Min(0f)]
    private float _explosionDamage = 40f;

    [SerializeField, Min(0f)]
    private float _explosionRadius = 2f;

    [SerializeField]
    private LayerMask _damageableMask = 1 << 6;

    private readonly HashSet<IDamageable> _damagedTargets = new HashSet<IDamageable>();
    private readonly Collider[] _overlapBuf = new Collider[32];
    private float _nextReadyTime;
    private bool _armedForSwing;
    private float _swingDamageScale = 1f;

    public void OverrideBaseDamage(ref float damage)
    {
        _armedForSwing = Time.time >= _nextReadyTime;
        if (_armedForSwing)
        {
            damage = _directDamage;
        }
    }

    public void OnSwing(in FireContext ctx)
    {
        _swingDamageScale = _directDamage > 0f ? ctx.BaseDamage / _directDamage : 1f;
    }

    public void OnHit(in HitContext ctx)
    {
        if (ctx.Weapon != WeaponKind.Sword || !_armedForSwing || ctx.Target == null)
        {
            return;
        }

        _armedForSwing = false;
        _nextReadyTime = Time.time + _cooldownSeconds;
        _damagedTargets.Clear();

        int count = Physics.OverlapSphereNonAlloc(
            ctx.Point,
            _explosionRadius,
            _overlapBuf,
            _damageableMask
        );
        for (int i = 0; i < count; i++)
        {
            Collider collider = _overlapBuf[i];
            IDamageable target = collider.GetComponentInParent<IDamageable>();
            if (
                target == null
                || object.ReferenceEquals(target, ctx.Target)
                || !_damagedTargets.Add(target)
            )
            {
                continue;
            }

            Vector3 point = collider.ClosestPoint(ctx.Point);
            Vector3 normal = point - ctx.Point;
            if (normal.sqrMagnitude > 0.000001f)
            {
                normal.Normalize();
            }
            else
            {
                normal = ctx.Normal;
            }

            target.TakeDamage(
                new DamageInfo(
                    _explosionDamage * _swingDamageScale,
                    point,
                    normal,
                    DamageType.Explosion,
                    DamageSource.SwordExplosion
                )
            );
            if (target.BuildsCombo)
            {
                GameManager.Instance?.ReportHitLanded(DamageType.Sword);
            }
        }

        _damagedTargets.Clear();
        Exploded?.Invoke(ctx.Point, _explosionRadius);
    }

    public void OnStack(int stackCount)
    {
        // #166では重複取得による効果の加算は行わない。
    }
}
