using System.Collections.Generic;
using UnityEngine;

public sealed class LaserModule : MonoBehaviour, IWeaponModule
{
    [SerializeField]
    private Transform _firePoint;

    private const float LaserDamage = 10f;
    private const float LaserFireInterval = 0.5f;
    private const float LaserRange = 40f;

    [SerializeField]
    [Tooltip("長押し中の1ダメージTickで命中させる対象数")]
    [Min(1)]
    private int _pierceCount = 3;

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        shots.Add(
            new ShotSpec
            {
                Kind = ShotKind.Piercing,
                Origin = _firePoint != null ? _firePoint.position : ctx.Origin,
                Direction = _firePoint != null ? _firePoint.forward : ctx.Direction,
                FirePoint = _firePoint,
                Damage = LaserDamage,
                FireInterval = LaserFireInterval,
                Range = LaserRange,
                PierceCount = Mathf.Max(1, _pierceCount),
                ReplacesBasic = true,
                UsesLaserEffect = true,
            }
        );
    }
    /// <summary>命中時の追加効果（ドレイン等）。爆発・伝播雷撃は弾なのでここではない。</summary>
}
