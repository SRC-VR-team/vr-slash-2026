using System.Collections.Generic;

/// <summary>
/// 脅威（IThreat）の自己登録型レジストリ。Enemy の EnemyHealth が Awake で名乗り、
/// 脅威インジケーター（#98）が LateUpdate で All を読む。
/// 鉄則：0件でも空を返すだけで、例外を投げない。
///
/// ★ヒント：SpawnPointRegistry が近いが、GetByWave のような絞り込みは無い。
///   All は _threats をそのまま返してよい（SpawnPointRegistry のような _buffer は不要）。
///   Register は null と二重登録を弾いてから追加する（SpawnPointRegistry.Register と同じガード）。
/// </summary>
public static class ThreatRegistry
{
    private static readonly List<IThreat> _threats = new List<IThreat>();

    /// <summary>登録中の脅威すべて。0件なら空。呼ぶ側は foreach するだけ。</summary>
    public static IReadOnlyList<IThreat> All => _threats;

    public static void Register(IThreat threat)
    {
        // TODO: null と二重登録を弾いてから _threats に追加する
        if (threat == null || _threats.Contains(threat))
            return;
        _threats.Add(threat);
    }

    public static void Unregister(IThreat threat)
    {
        // TODO: _threats から threat を消す
        if (threat == null)
            return;
        _threats.Remove(threat);
    }
}
