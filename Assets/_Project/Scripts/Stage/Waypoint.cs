using UnityEngine;

/// <summary>
/// 経路の制御点（#33）。<b>位置だけ</b>を持つ印で、曲線を作るのは ShipPath。
/// Catmull-Rom は制御点を必ず通るので、置いた場所がそのまま経路になる（ハンドル調整は不要）。
/// </summary>
public sealed class Waypoint : MonoBehaviour
{
    private void OnDrawGizmos()
    {
        // 制御点そのものは小さく。焼いた曲線は ShipPath 側が描く。
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, 0.25f);
    }
}
