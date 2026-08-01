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
    public float Damage;

    /// <summary>Spread 用。1回の射撃で飛ぶペレット数。</summary>
    public int PelletCount;

    /// <summary>Spread 用。拡散角（度）。</summary>
    public float SpreadAngle;

    /// <summary>Piercing 用。貫通する体数。</summary>
    public int PierceCount;

    /// <summary>Homing 用。飛ばす弾の Prefab（アセット参照）。</summary>
    public GameObject ProjectilePrefab;

    /// <summary>
    /// 基本の単発射撃。「弾を追加するモジュールが1つも無いとき」のフォールバック【確定】。
    /// モジュール側は「自分が基本射撃を消すべきか」を考えなくてよい。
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
            ProjectilePrefab = null,
        };
    }
}

/// <summary>読み取り専用の発射情報。モジュールはこれを書き換えず、撃つ弾のリストに追加する。</summary>
public readonly struct FireContext
{
    public readonly Vector3 Origin;
    public readonly Vector3 Direction;
    public readonly float BaseDamage;

    public FireContext(Vector3 origin, Vector3 direction, float baseDamage)
    {
        Origin = origin;
        Direction = direction;
        BaseDamage = baseDamage;
    }
}

/// <summary>命中1件ぶんの情報。爆発・伝播雷撃・ドレインはこれを見て発動する。</summary>
public readonly struct HitContext
{
    public readonly Vector3 Point;
    public readonly Vector3 Normal;

    /// <summary>当たった相手。null のこともある（何にも当たらなかった着弾点など）。</summary>
    public readonly IDamageable Target;

    public readonly float DealtDamage;

    public HitContext(Vector3 point, Vector3 normal, IDamageable target, float dealtDamage)
    {
        Point = point;
        Normal = normal;
        Target = target;
        DealtDamage = dealtDamage;
    }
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

    /// <summary>常時の補正（HP低下時攻撃アップ等）。</summary>
    void ModifyDamage(ref float damage) { }

    /// <summary>撃つ弾をリストに足すだけ。他のモジュールの存在を知らない。</summary>
    void OnFire(in FireContext ctx, List<ShotSpec> shots) { }

    /// <summary>命中時の追加効果（爆発・伝播雷撃・ドレイン等）。</summary>
    void OnHit(in HitContext ctx) { }
}
