/// <summary>状態異常の種類。</summary>
public enum StatusKind
{
    /// <summary>継続ダメージ（剣モジュール）。</summary>
    DamageOverTime,

    /// <summary>伝播雷撃の被雷マーク（銃モジュール）。</summary>
    Shocked,
}

/// <summary>付与する状態異常1件ぶん。</summary>
public readonly struct StatusInfo
{
    public readonly StatusKind Kind;

    /// <summary>1秒あたりの効果量（継続ダメージなら毎秒ダメージ）。</summary>
    public readonly float AmountPerSecond;

    /// <summary>持続秒数。</summary>
    public readonly float Duration;

    public StatusInfo(StatusKind kind, float amountPerSecond, float duration)
    {
        Kind = kind;
        AmountPerSecond = amountPerSecond;
        Duration = duration;
    }
}

/// <summary>
/// 状態異常を受けられる物。継続ダメージ等の「効果の持続」は受け手側が持つ（#51）。
/// 武器側が敵への参照を持ち続けると破棄済み参照になるため、持続処理は敵側（EnemyHealth）に置く。
/// </summary>
public interface IStatusReceiver
{
    void ApplyStatus(in StatusInfo info);
}
