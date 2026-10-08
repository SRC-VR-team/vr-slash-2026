using UnityEngine;

/// <summary>
/// 水面の板をプレイヤーに追従させる。
///
/// なぜ追従が要るか:
///   船は経路に沿って何百 m も進むので、固定の板だとすぐ端が見える。
///   板を常に足元へ動かし、模様はシェーダー側がワールド座標から作るので、
///   板が動いても水面は滑らず、無限の海に見える。
///
/// ★高さは動かさないこと。
///   水面 Y = 0 は #40 で確定した契約で、ShipMover は経路の Pose（Y=0）をそのまま入れ、
///   EnemyMotor は WaterlineOffset を絶対 Y として使っている。
///   ここで上下させると船と敵が水面から外れる。
/// </summary>
public sealed class WaterSurface : MonoBehaviour
{
    [Header("水面の高さ（ワールド Y）。★#40 の契約は 0")]
    [SerializeField]
    private float _waterlineY = 0f;

    [Header("追従を切ると、置いた場所に留まる")]
    [SerializeField]
    private bool _followPlayer = true;

    private void LateUpdate()
    {
        Follow();
    }

    private void Follow()
    {
        Vector3 p = transform.position;

        p.y = _waterlineY;
        if (!_followPlayer || PlayerRegistry.Player == null)
        {
            transform.position = p;
            return;
        }

        p.x = PlayerRegistry.Player.position.x;
        p.z = PlayerRegistry.Player.position.z;
        transform.position = p;
    }
}
