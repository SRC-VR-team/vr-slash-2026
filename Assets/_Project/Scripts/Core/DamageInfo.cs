using UnityEngine;

/// <summary>ダメージの発生源。演出の出し分けと集計に使う。</summary>
public enum DamageType
{
    Gun,
    Sword,
    EnemyMelee,
    Obstacle,
}

/// <summary>1回の被ダメージを表す値。使うときに new する。</summary>
public readonly struct DamageInfo
{
    public readonly float Amount;

    /// <summary>ヒット位置（エフェクト・斬断平面の材料）。</summary>
    public readonly Vector3 Point;

    /// <summary>ヒット法線（エフェクト・斬断平面の材料）。</summary>
    public readonly Vector3 Normal;

    public readonly DamageType Type;

    public DamageInfo(float amount, Vector3 point, Vector3 normal, DamageType type)
    {
        Amount = amount;
        Point = point;
        Normal = normal;
        Type = type;
    }
}

/// <summary>
/// ダメージを受けられる物すべてが実装する。敵・破壊可能障害物・プレイヤー共通。
/// 武器側は「当たった物が IDamageable なら TakeDamage を呼ぶ」だけでよく、タグで分岐しない。
/// </summary>
public interface IDamageable
{
    void TakeDamage(in DamageInfo info);

    /// <summary>
    /// この対象への命中をコンボに数えるか。【確定】敵 = true / 障害物 = false / プレイヤー = false。
    /// コンボは「敵との戦闘」に対する報酬であり、障害物撃ちでは稼がせない。
    /// </summary>
    bool BuildsCombo { get; }
}
