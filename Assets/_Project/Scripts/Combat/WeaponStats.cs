using System;

/// <summary>
/// 武器の攻撃パラメータ。damage / fireRate / range をフィールドでバラバラに持たず、
/// 1つの構造体にまとめる。こうすると強化適用（#51）が「ここに加算するだけ」で済む。
/// [Serializable] を付けると Inspector に展開表示される。
/// </summary>
[Serializable]
public struct WeaponStats
{
    /// <summary>1発の基礎ダメージ。</summary>
    public float Damage;

    /// <summary>1秒あたりの発射数。発射レート制限に使う。</summary>
    public float FireRate;

    /// <summary>射程（m）。これより遠くは当たらない。</summary>
    public float Range;
}
