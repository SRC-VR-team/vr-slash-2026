using System.Collections.Generic;
using UnityEngine;

public sealed class LaserModule : MonoBehaviour, IWeaponModule
{
    [SerializeField]
    private int _pierceCount = 0;

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        shots.Add(
            new ShotSpec
            {
                Kind = ShotKind.Piercing,
                Origin = ctx.Origin,
                Direction = ctx.Direction,
                Damage = ctx.BaseDamage,
                PierceCount = _pierceCount,
                ReplacesBasic = true,
            }
        );
    }
    /// <summary>命中時の追加効果（ドレイン等）。爆発・伝播雷撃は弾なのでここではない。</summary>
}
