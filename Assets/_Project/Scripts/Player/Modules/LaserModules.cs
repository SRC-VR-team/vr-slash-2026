using System.Collections.Generic;
using UnityEngine;

public sealed class LaserModule : MonoBehaviour, IWeaponModule
{
    [SerializeField]
    [Tooltip("長押し中の1ダメージTickで命中させる対象数")]
    [Min(1)]
    private int _pierceCount = 3;

    [SerializeField]
    private GameObject _effectPrefab;

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        // GunWeapon の発射間隔ごとに1回のダメージTickとして扱う。
        shots.Add(
            new ShotSpec
            {
                Kind = ShotKind.Piercing,
                Origin = ctx.Origin,
                Direction = ctx.Direction,
                Damage = ctx.BaseDamage,
                PierceCount = Mathf.Max(1, _pierceCount),
                ReplacesBasic = true,
                EffectPrefab = _effectPrefab,
            }
        );
    }
    /// <summary>命中時の追加効果（ドレイン等）。爆発・伝播雷撃は弾なのでここではない。</summary>
}
