using System.Collections.Generic;
using UnityEngine;

public sealed class ShotgunModule : MonoBehaviour, IWeaponModule
{
    [SerializeField, Min(1)]
    private int _pelletCount = 8;

    [SerializeField, Range(0f, 180f)]
    private float _spreadAngle = 15f;

    [SerializeField, Min(0f)]
    private float _damage = 15f;

    [SerializeField, Min(0f)]
    private float _fireInterval;

    [SerializeField, Min(0f)]
    private float _range;

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        shots.Add(
            new ShotSpec
            {
                Kind = ShotKind.Spread,
                Origin = ctx.Origin,
                Direction = ctx.Direction,
                Damage = _damage,
                ApplyDamageModifiers = true,
                FireInterval = _fireInterval,
                Range = _range,
                PelletCount = Mathf.Max(1, _pelletCount),
                SpreadAngle = Mathf.Max(0f, _spreadAngle),
                ReplacesBasic = true,
            }
        );
    }
}
