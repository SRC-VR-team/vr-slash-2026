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

    /// <summary>効果を発生させる間隔。Shocked など間隔を持たない状態は0でよい。</summary>
    public readonly float TickInterval;

    public StatusInfo(StatusKind kind, float amountPerSecond, float duration)
        : this(kind, amountPerSecond, duration, 0f)
    {
    }

    public StatusInfo(
        StatusKind kind,
        float amountPerSecond,
        float duration,
        float tickInterval)
    {
        Kind = kind;
        AmountPerSecond = amountPerSecond;
        Duration = duration;
        TickInterval = tickInterval;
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

/// <summary>
/// 状態異常を今受け付けられるかを事前に答えられる受け手。
/// 付与の成否で演出を切り替える側（裂傷のE-6置き換えなど）が、撃破済みや障害物への空振りを避けるために使う。
/// 実装していない受け手は常に受け付けるものとして扱う。
/// </summary>
public interface IStatusAcceptor
{
    bool CanReceiveStatus(StatusKind kind);
}
