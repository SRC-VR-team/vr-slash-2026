using UnityEngine;

/// <summary>
/// 敵1種類ぶんの数値（#36）。コード変更なしで調整できるよう外に出す。
/// .asset のオーナーは Enemy 担当。
/// </summary>
[CreateAssetMenu(menuName = "Game/EnemyData")]
public class EnemyData : ScriptableObject
{
    public float Hp;

    public float AttackPoint;

    public float Speed;

    public int Score;

    public int Exp;

    /// <summary>
    /// プレイヤーからどれだけ離れた位置に取り付くか（m・#44）。
    /// 接近を止める距離であり、同時に散開する円の半径でもある。
    /// ★#45 の攻撃範囲より小さくしないと、敵が届かない位置で止まって一度も攻撃しない。
    /// </summary>
    public float KeepDistance;

    /// <summary>
    /// 水面からの Y オフセット（#44）。EnemyMotor がこの高さに固定して揺らす。
    /// ★プラスで浮き、マイナスで沈む。モデルのピボットは足元中心のままでよく、
    /// 水面に浮かせる高さはここで決める。
    /// </summary>
    public float WaterlineOffset;
}
