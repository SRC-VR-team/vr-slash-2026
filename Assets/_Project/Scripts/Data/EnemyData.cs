using UnityEngine;

/// <summary>
/// 敵1種類ぶんの数値（#36）。コード変更なしで調整できるよう外に出す。
/// .asset のオーナーは Enemy 担当。
/// </summary>
[CreateAssetMenu(menuName = "Game/EnemyData")]
public class EnemyData : ScriptableObject
{
    public float Hp;

    public float Speed;

    public int Score;

    public int Exp;

    /// <summary>
    /// プレイヤーからどれだけ離れた位置に取り付くか（m・#44）。
    /// 接近を止める距離であり、同時に散開する円の半径でもある。
    /// ★#45 の攻撃範囲より小さくしないと、敵が届かない位置で止まって一度も攻撃しない。
    /// </summary>
    public float KeepDistance;

    /// <summary>1回の攻撃で与えるダメージ（#45）。</summary>
    public float AttackPoint;

    /// <summary>
    /// 攻撃を始められる距離（m・#45）。当たり判定の半径も同じ値を使う。
    /// ★KeepDistance より大きくすること。小さいと敵が届かない位置で止まって一度も攻撃しない。
    /// </summary>
    public float Range;

    /// <summary>
    /// 攻撃と攻撃の間隔（秒・#45）。硬直が明けてから次の攻撃に入れるまでの待ち。
    /// ★予兆やモーションの尺はここに入れない（あちらは EnemyAttack 側で、M2 でクリップに移る）。
    /// </summary>
    public float AttackInterval;

    /// <summary>
    /// 水面からの Y オフセット（#44）。EnemyMotor がこの高さに固定して揺らす。
    /// ★プラスで浮き、マイナスで沈む。モデルのピボットは足元中心のままでよく、
    /// 水面に浮かせる高さはここで決める。
    /// </summary>
    public float WaterlineOffset;
}
