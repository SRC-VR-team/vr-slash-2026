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
    /// 水面からの沈み込み量（#44）。モデルのピボットは足元中心のままでよく、
    /// 水面に浮かせる高さはここで決める。
    /// </summary>
    public float WaterlineOffset;
}
