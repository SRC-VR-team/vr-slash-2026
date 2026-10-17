using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 伝播雷撃モジュール（#169）。射撃内容を ShotSpec として追加するだけで、
/// 判定・ダメージ・伝播・エフェクトの実行は担当しない。
/// </summary>
public sealed class ChainLightningModule : MonoBehaviour, IWeaponModule
{
    [SerializeField] private Transform _firePoint;

    [SerializeField]
    [Tooltip("最初に命中した対象以外へ伝播する最大対象数")]
    [Min(1)]
    private int _chainCount = 6;

    [SerializeField]
    [Tooltip("伝播1回あたりのダメージ")]
    [Min(0f)]
    private float _damage = 40f;

    [SerializeField]
    [Tooltip("伝播先を探す半径（m）")]
    [Min(0f)]
    private float _chainRadius = 2f;

    [SerializeField]
    [Tooltip("被雷（Shocked）の持続秒数")]
    [Min(0f)]
    private float _shockDuration = 3f;

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        shots.Add(
            new ShotSpec
            {
                Kind = ShotKind.Lightning,
                Origin = _firePoint != null ? _firePoint.position : ctx.Origin,
                Direction = _firePoint != null ? _firePoint.forward : ctx.Direction,
                FirePoint = _firePoint,
                Damage = _damage,
                ChainCount = Mathf.Max(1, _chainCount),
                ChainRadius = _chainRadius,
                ShockDuration = _shockDuration,
                ReplacesBasic = false,
            }
        );
    }
}
