using UnityEngine;

/// <summary>
/// 1回の振りの「今このフレームの刃」を運ぶ値（#150）。
/// 作るのは <see cref="SwordSwingDetector"/> だけで、購読側（<see cref="SwordWeapon"/> /
/// <see cref="SwordSlashEffectPlayer"/>）は読むだけ。
/// </summary>
public readonly struct SwordSwing
{
    public SwordSwing(
        Vector3 rootPosition,
        Vector3 tipPosition,
        Vector3 previousTipPosition,
        Vector3 tipVelocity
    )
    {
        RootPosition = rootPosition;
        TipPosition = tipPosition;
        PreviousTipPosition = previousTipPosition;
        TipVelocity = tipVelocity;
    }

    /// <summary>刃の根元（鍔side）のワールド位置。</summary>
    public Vector3 RootPosition { get; }

    /// <summary>今フレームの刃先のワールド位置。</summary>
    public Vector3 TipPosition { get; }

    /// <summary>
    /// 掃引(スイープ)の始点になる刃先のワールド位置。
    /// 開始したフレームでは、しきい値を超え始めたフレームまで戻した位置になる（#150 レビュー指摘 A3）。
    /// </summary>
    public Vector3 PreviousTipPosition { get; }

    /// <summary>
    /// 刃先の速度（m/s）。船（PlayerRig）に対する相対速度を、ワールドの向きで表したもの。
    /// 船の移動は含まない（#150 レビュー指摘 A1）。
    /// </summary>
    public Vector3 TipVelocity { get; }

    /// <summary>刃の伸びている向き（根元 → 先端）。</summary>
    public Vector3 BladeDirection => TipPosition - RootPosition;
}
