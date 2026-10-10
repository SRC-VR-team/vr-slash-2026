using UnityEngine;

/// <summary>
/// 剣で命中した相手へ、確率で敵側処理の継続ダメージ（裂傷）を付与する。
/// 成功した命中だけ斬撃エフェクト（E-1/E-2）を出さず、付与通知を受けたE-6に置き換える。
/// 斬撃エフェクトは OnHit より先に再生されるため、成否は <see cref="ReplacesSlashEffect"/> の問い合わせ時点で決め、
/// 同じフレーム・同じ標的の OnHit ではその結果を使う（問い合わせがなければ OnHit で抽選する）。
/// </summary>
public sealed class DoTModule : MonoBehaviour, IWeaponModule, ISlashEffectReplacer
{
    [Header("裂傷")]
    [Tooltip("命中ごとに裂傷が成功する確率。成功した命中だけ斬撃エフェクトをE-6へ置き換える")]
    [SerializeField, Range(0f, 1f)]
    private float _activationChance = 0.05f;

    [SerializeField, Min(0f)]
    private float _damagePerTick = 5f;

    [SerializeField, Min(0.0001f)]
    private float _tickInterval = 1.5f;

    [SerializeField, Min(0f)]
    private float _duration = 12f;

    private IDamageable _rolledTarget;
    private int _rolledFrame = -1;
    private bool _rolledSuccess;

    public bool ReplacesSlashEffect(IDamageable target)
    {
        return TryGetReceiver(target, out _) && RollActivation(target);
    }

    public void OnHit(in HitContext ctx)
    {
        if (ctx.Weapon != WeaponKind.Sword || !TryGetReceiver(ctx.Target, out IStatusReceiver receiver))
        {
            return;
        }

        bool success = RollActivation(ctx.Target);
        ClearRoll();
        if (!success)
        {
            return;
        }

        receiver.ApplyStatus(
            new StatusInfo(
                StatusKind.DamageOverTime,
                _damagePerTick / _tickInterval,
                _duration,
                _tickInterval
            )
        );
    }

    public void OnStack(int stackCount)
    {
        // #165では同一UpgradeDataの再取得による数値加算を未定義とし、1インスタンスを維持する。
    }

    private bool TryGetReceiver(IDamageable target, out IStatusReceiver receiver)
    {
        receiver = target as IStatusReceiver;
        if (receiver == null || !HasValidValues())
        {
            return false;
        }

        // 撃破済み・障害物など付与されない相手では抽選しない（斬撃エフェクトだけ消えるのを防ぐ）。
        return !(target is IStatusAcceptor acceptor) || acceptor.CanReceiveStatus(StatusKind.DamageOverTime);
    }

    private bool HasValidValues()
    {
        return IsValid(_damagePerTick) &&
               IsValid(_tickInterval) &&
               IsValid(_duration) &&
               _damagePerTick > 0f &&
               _tickInterval > 0f &&
               _duration > 0f;
    }

    private bool RollActivation(IDamageable target)
    {
        int frame = Time.frameCount;
        if (_rolledFrame == frame && ReferenceEquals(_rolledTarget, target))
        {
            return _rolledSuccess;
        }

        float chance = IsValid(_activationChance) ? Mathf.Clamp01(_activationChance) : 0f;
        // Random.value は 1 を含むので、確率1は抽選せず必ず成功させる。
        _rolledSuccess = chance >= 1f || (chance > 0f && Random.value < chance);
        _rolledTarget = target;
        _rolledFrame = frame;
        return _rolledSuccess;
    }

    private void ClearRoll()
    {
        _rolledTarget = null;
        _rolledFrame = -1;
        _rolledSuccess = false;
    }

    private static bool IsValid(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
