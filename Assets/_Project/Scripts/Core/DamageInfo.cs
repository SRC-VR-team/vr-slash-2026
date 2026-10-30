using UnityEngine;

/// <summary>ダメージの発生源。演出の出し分けと集計に使う。</summary>
public enum DamageType
{
    Gun,
    Sword,
    EnemyMelee,
    Obstacle,
    Explosion,
}

/// <summary>1回の被ダメージを表す値。使うときに new する。</summary>
public readonly struct DamageInfo
{
    public readonly float Amount;

    /// <summary>ヒット位置。斬断平面が通る点になる。</summary>
    public readonly Vector3 Point;

    /// <summary>
    /// <b>この一撃で割れる面の法線</b>（Point とあわせて斬断平面になる・#57）。
    ///
    /// ★2026-09-04 に規約を確定させた。以前は「(攻撃者の位置 − 接触点).normalized」と
    ///   書かれていたが、それだと剣で薙いでも輪切りになり、斬った軌跡と一致しない。
    ///   読んでいる場所が1つも無かったので、意味のあるほうへ寄せた。
    ///
    ///   剣（#39）  … 刃が薙いだ面の法線。SwordWeapon.SweptPlane（刃と刃先の速度が張る面）から取る
    ///   銃（#38）  … 着弾面の法線（RaycastHit.normal）。弾が当たった面で割れる
    ///   その他     … 進行方向に垂直な面でよい。切断しないなら何を入れても構わない
    ///
    /// ★必ず単位ベクトルにする（長さが混ざると Plane も Dot の閾値も壊れる）。
    /// </summary>
    public readonly Vector3 Normal;

    public readonly DamageType Type;

    /// <summary>何で与えたか（プレイログの内訳用）。省略すると Unknown。</summary>
    public readonly DamageSource Source;

    public DamageInfo(
        float amount,
        Vector3 point,
        Vector3 normal,
        DamageType type,
        DamageSource source = DamageSource.Unknown
    )
    {
        Amount = amount;
        Point = point;
        Normal = normal;
        Type = type;
        Source = source;
    }
}

/// <summary>
/// ダメージの出どころの内訳（プレイログ用）。「参加者がどの攻撃で敵を倒しているか」を知るために使う。
/// ★挙動の分岐には使わない（切断するかどうか等は DamageType で決める）。
/// ★CSV の列名になるので、名前を変えると過去のログと突き合わせられなくなる。
/// </summary>
public enum DamageSource
{
    Unknown,

    /// <summary>銃の通常弾。</summary>
    GunShot,
    GunShotgun,
    GunLaser,
    GunHoming,
    GunExplosive,
    GunLightning,

    /// <summary>剣の振り（剣の爆発モジュールの直撃も含む）。</summary>
    SwordSlash,
    SwordCharge,
    SwordDoT,

    /// <summary>剣の爆発モジュールの周囲ダメージ。</summary>
    SwordExplosion,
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
