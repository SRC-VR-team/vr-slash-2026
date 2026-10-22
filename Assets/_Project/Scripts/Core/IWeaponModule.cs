using System.Collections.Generic;
using UnityEngine;

/// <summary>強化パーツがどちらの武器に付くか。剣と銃のモジュールは完全に別系統。</summary>
public enum WeaponKind
{
    Sword,
    Gun,
}

/// <summary>撃つ弾の種類。新しい撃ち方を足すときだけ増える。</summary>
public enum ShotKind
{
    Hitscan,
    Spread,
    Piercing,
    Homing,
    Explosive,
    Lightning,
}

/// <summary>
/// 1発ぶんの射撃指定。各モジュールがこれをリストに足し、GunWeapon が Kind に応じて撃つ。
/// モジュール同士が同じ変数を取り合わないので、組み合わせの定義がそもそも要らない。
/// </summary>
public struct ShotSpec
{
    public ShotKind Kind;
    public Vector3 Origin;
    public Vector3 Direction;
    /// <summary>パーツの発射基準。持続演出の追従と同一銃口の発光の集約に使う。</summary>
    public Transform FirePoint;
    public float Damage;
    public bool ApplyDamageModifiers;

    /// <summary>For replacement shots: interval in seconds. Zero uses the weapon fire rate.</summary>
    public float FireInterval;

    /// <summary>Maximum shot distance in meters. Zero uses the weapon range.</summary>
    public float Range;

    /// <summary>Spread 用。1回の射撃で飛ぶペレット数。</summary>
    public int PelletCount;

    /// <summary>Spread 用。円錐全体の開き角（度）。</summary>
    public float SpreadAngle;

    /// <summary>Piercing 用。1回の射撃またはダメージTickで命中させる対象数。</summary>
    public int PierceCount;

    /// <summary>Explosive 用。着弾点を中心に巻き込む半径（m）。</summary>
    public float ExplosionRadius;

    /// <summary>Explosive 用。直撃した対象へ与えるダメージ。</summary>
    public float DirectDamage;

    /// <summary>Explosive 用。範囲ダメージを半減する距離の閾値（m）。</summary>
    public float ExplosionFalloffThreshold;

    /// <summary>Explosive 用。弾の飛翔速度（m/s）。</summary>
    public float ProjectileSpeed;

    /// <summary>Explosive 用。何にも当たらない場合に爆発するまでの秒数。</summary>
    public float ProjectileFuseSeconds;

    /// <summary>Lightning 用。最初に当たった相手から何体へ伝播するか。</summary>
    public int ChainCount;

    /// <summary>Lightning 用。伝播の探索半径（m）。</summary>
    public float ChainRadius;

    /// <summary>Lightning 用。伝播先に付与する Shocked の持続秒数。</summary>
    public float ShockDuration;

    /// <summary>Homing 用。飛ばす弾の Prefab（アセット参照）。</summary>
    public GameObject ProjectilePrefab;

    /// <summary>Prefabを使わず、武器側でレーザー演出を生成・再利用する弾か。</summary>
    public bool UsesLaserEffect;

    /// <summary>
    /// この弾が基本射撃の代わりになるか（#49）。
    /// true  = 代替系（ショットガン・レーザー）。これが1つでもあれば基本射撃は出ない。
    /// false = 追加系（ホーミング・爆発・伝播雷撃）。基本射撃と一緒に出る。
    /// GunWeapon はこのフラグだけを見て、どのモジュールが付いているかは知らない。
    /// </summary>
    public bool ReplacesBasic;

    /// <summary>
    /// 基本の単発射撃。「ReplacesBasic の弾が1つも無いとき」のフォールバック【確定】。
    /// モジュール側は「自分の弾が基本射撃の代わりになるか」を宣言するだけでよい。
    /// </summary>
    public static ShotSpec Basic(in FireContext ctx)
    {
        return new ShotSpec
        {
            Kind = ShotKind.Hitscan,
            Origin = ctx.Origin,
            Direction = ctx.Direction,
            Damage = ctx.BaseDamage,
            PelletCount = 1,
            SpreadAngle = 0f,
            PierceCount = 0,
            ExplosionRadius = 0,
            DirectDamage = 0,
            ExplosionFalloffThreshold = 0,
            ProjectileSpeed = 0,
            ProjectileFuseSeconds = 0,
            ChainCount = 0,
            ChainRadius = 0,
            ShockDuration = 0,
            ReplacesBasic = false,
            ProjectilePrefab = null,
            UsesLaserEffect = false,
        };
    }
}

/// <summary>読み取り専用の発射情報。モジュールはこれを書き換えず、撃つ弾のリストに追加する。</summary>
public readonly struct FireContext
{
    public readonly Vector3 Origin;
    public readonly Vector3 Direction;
    public readonly float BaseDamage;
    public readonly Vector3 SwingDirection;
    public readonly Vector3 CutPlaneNormal;

    public FireContext(
        Vector3 origin,
        Vector3 direction,
        float baseDamage,
        Vector3 swingDirection = default,
        Vector3 cutPlaneNormal = default)
    {
        Origin = origin;
        Direction = direction;
        BaseDamage = baseDamage;
        SwingDirection = swingDirection;
        CutPlaneNormal = cutPlaneNormal;
    }
}

/// <summary>命中1件ぶんの情報。武器と（銃の場合は）弾の種類、対象、ダメージを表す。</summary>
public readonly struct HitContext
{
    public readonly Vector3 Point;
    public readonly Vector3 Normal;

    /// <summary>当たった相手。null のこともある（何にも当たらなかった着弾点など）。</summary>
    public readonly IDamageable Target;

    public readonly float DealtDamage;

    /// <summary>命中を発生させた武器。</summary>
    public readonly WeaponKind Weapon;

    /// <summary>銃の命中で実行された弾種。剣の命中では意味を持たない。</summary>
    public readonly ShotKind Shot;

    public HitContext(
        Vector3 point,
        Vector3 normal,
        IDamageable target,
        float dealtDamage,
        WeaponKind weapon,
        ShotKind shot)
    {
        Point = point;
        Normal = normal;
        Target = target;
        DealtDamage = dealtDamage;
        Weapon = weapon;
        Shot = shot;
    }
}

/// <summary>銃の発射体から命中結果を受け取り、共通命中処理へ渡す。</summary>
public interface IShotHitReceiver
{
    void ReportShotHit(in HitContext ctx);
}

/// <summary>モジュールを装着される武器。モジュールから武器へ問い合わせる口。</summary>
public interface IWeaponHost
{
    WeaponKind Kind { get; }

    /// <summary>モジュールの見た目や判定の基準になる Transform。</summary>
    Transform Transform { get; }
}

/// <summary>
/// 武器に装着されるパーツ。必要なフックだけ実装すればよい（既定は何もしない）。
/// 武器側はモジュールの中身を知らず、発射時と命中時にフックを回すだけ。
/// 新しいモジュールが増えても武器側のコードは変わらない（IDamageable と同じ考え方）。
/// </summary>
public interface IWeaponModule
{
    /// <summary>装着時に1回だけ呼ばれる。</summary>
    void OnAttach(IWeaponHost host) { }

    /// <summary>同じ強化を再取得したときに呼ばれる。引数は取得後の累積スタック数。</summary>
    void OnStack(int stackCount) { }

    /// <summary>剣を振り始めた瞬間に1回だけ呼ばれる。</summary>
    void OnSwing(in FireContext ctx) { }

    /// <summary>常時の補正（HP低下時攻撃アップ等）。</summary>
    void ModifyDamage(ref float damage) { }

    /// <summary>撃つ弾をリストに足すだけ。他のモジュールの存在を知らない。</summary>
    void OnFire(in FireContext ctx, List<ShotSpec> shots) { }

    /// <summary>命中時の追加効果（ドレイン等）。爆発・伝播雷撃は弾なのでここではない。</summary>
    void OnHit(in HitContext ctx) { }
}

public interface IWeaponBaseDamageOverride
{
    void OverrideBaseDamage(ref float damage);
}

/// <summary>射撃結果に合わせて再生するレーザー演出。</summary>
public interface ILaserShotEffect
{
    /// <summary>長押し中の表示を開始する。表示は Stop まで継続する。</summary>
    void Play(Vector3 origin, Vector3 direction, float length);

    /// <summary>ダメージTickとは独立して、表示の姿勢・長さだけを更新する。</summary>
    void Refresh(Vector3 origin, Vector3 direction, float length);

    /// <summary>停止の残光が消えるまでの間、起点だけを追従させる。停止中以外は何もしない。</summary>
    void FollowStopping(Vector3 origin);

    void Stop();
}
