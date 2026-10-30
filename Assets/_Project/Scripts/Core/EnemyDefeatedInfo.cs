using UnityEngine;

/// <summary>
/// 敵1体の撃破報告。敵はスコア計算式を知らず、素点だけを渡す。
/// </summary>
public readonly struct EnemyDefeatedInfo
{
    public readonly int Score;
    public readonly int Exp;
    public readonly Vector3 Position;

    /// <summary>どのウェーブの敵だったか（集計用）。</summary>
    public readonly int WaveId;

    /// <summary>
    /// 出現から撃破までの秒数（難易度判定の「平均処理時間」に使う・#64）。
    /// 計測は敵側（EnemyHealth）が行う。後から足すと Enemy 側の全実装を触ることになるため契約に含める。
    /// </summary>
    public readonly float AliveSeconds;

    /// <summary>とどめを刺した攻撃の種類（Sword なら切断で倒した）。プレイログ用。</summary>
    public readonly DamageType KilledBy;

    /// <summary>とどめを刺した攻撃の内訳（どのモジュールか）。プレイログ用。</summary>
    public readonly DamageSource Source;

    public EnemyDefeatedInfo(
        int score,
        int exp,
        Vector3 position,
        int waveId,
        float aliveSeconds,
        DamageType killedBy = DamageType.Gun,
        DamageSource source = DamageSource.Unknown
    )
    {
        Score = score;
        Exp = exp;
        Position = position;
        WaveId = waveId;
        AliveSeconds = aliveSeconds;
        KilledBy = killedBy;
        Source = source;
    }
}
