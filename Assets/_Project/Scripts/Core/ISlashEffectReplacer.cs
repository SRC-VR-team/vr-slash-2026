/// <summary>
/// 剣の斬撃エフェクト（E-1/E-2）を、命中ごとに別の演出へ置き換えるモジュールの読み取り口。
/// 斬撃エフェクトはモジュールの OnHit より先に再生されるため、同じ命中の OnHit と同じ判定結果をここで先に返す。
/// </summary>
public interface ISlashEffectReplacer
{
    /// <summary>この標的への命中で斬撃エフェクトを出さず、モジュール側の演出に置き換えるか。</summary>
    bool ReplacesSlashEffect(IDamageable target);
}
