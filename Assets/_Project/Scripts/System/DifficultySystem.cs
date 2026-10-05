using System;
using UnityEngine;

/// <summary>
/// 1ステージぶんの計測値。<b>InStage 開始時にクリアする</b>。
/// クリアし忘れると前のステージの数字が混ざって評価が壊れる。
/// </summary>
public sealed class StageStats
{
    public int SpawnedCount;
    public int DefeatedCount;
    public int DamageTakenCount;
    public int PeakAlive;
    public float TotalAliveSeconds;

    /// <summary>撃破数 ÷ 出現数。湧いた敵を捌き切れたか。難易度に依存しない。</summary>
    public float KillRatio => SpawnedCount > 0 ? (float)DefeatedCount / SpawnedCount : 1f;

    /// <summary>AliveSeconds の平均。1体をどれだけ早く倒せるか。敵数に依らない。</summary>
    public float AvgAliveSeconds => DefeatedCount > 0 ? TotalAliveSeconds / DefeatedCount : 0f;

    public void Clear()
    {
        SpawnedCount = 0;
        DefeatedCount = 0;
        DamageTakenCount = 0;
        PeakAlive = 0;
        TotalAliveSeconds = 0f;
    }
}

/// <summary>
/// 動的難易度調整（#64）。M1 で入れるのは計測と接続の配線まで。数値の詰めは M2 以降。
///
/// ★指標は必ず難易度に依存しない形に正規化する。
/// 「秒あたり撃破数」は難易度を上げると自動的に上がるので使わない
/// （難易度↑ → 撃破ペース↑ → さらに難易度↑ の正のフィードバックで際限なく上がる）。
/// </summary>
public sealed class DifficultySystem : MonoBehaviour, IGameStateResettable
{
    private const int MinDifficulty = 1;
    private const int MaxDifficulty = 7;

    /// <summary>初期値。中央から始める。</summary>
    [SerializeField]
    private int _initialDifficulty = 4;

    [SerializeField]
    private float _fastSeconds = 6f;

    [SerializeField]
    private int _manyHits = 3;

    [SerializeField]
    private int _overwhelmed = 12;

    public static event Action<int, int> OnDifficultyChanged;

    private readonly StageStats _stats = new StageStats();

    public int Difficulty { get; private set; } = 4;

    public StageStats Stats => _stats;

    /// <summary>このセッション（Title から始まってから）の撃破総数。スコアボード用（#191）。</summary>
    public int SessionDefeatedCount { get; private set; }

    public void ReportEnemiesSpawned(int count)
    {
        _stats.SpawnedCount += count;
    }

    public void ReportEnemyDefeated(in EnemyDefeatedInfo info)
    {
        _stats.DefeatedCount++;
        _stats.TotalAliveSeconds += info.AliveSeconds;
        SessionDefeatedCount++;
    }

    /// <summary>
    /// Intermission に入った瞬間に<b>1回だけ</b>評価する。
    /// Update で毎フレーム評価すると難易度が揺れる。
    /// </summary>
    public void EvaluateOnIntermission()
    {
        int delta = Evaluate(_stats);
        if (delta == 0)
        {
            return;
        }

        int prev = Difficulty;
        Difficulty = Mathf.Clamp(Difficulty + delta, MinDifficulty, MaxDifficulty);
        if (Difficulty != prev)
        {
            Debug.Log($"{prev} -> {Difficulty}");
            OnDifficultyChanged?.Invoke(prev, Difficulty);
        }
    }

    /// <summary>計測値はステージ単位。難易度そのものは維持する。</summary>
    public void ResetStage()
    {
        _stats.Clear();
    }

    /// <summary>
    /// 難易度は ResetSession でだけ初期値に戻す。
    /// ResetStage（コンティニュー）で戻すと、コンティニューが実質的な難易度リセット手段になる。
    /// </summary>
    public void ResetSession()
    {
        ResetStage();
        SessionDefeatedCount = 0;

        int prev = Difficulty;
        Difficulty = Mathf.Clamp(_initialDifficulty, MinDifficulty, MaxDifficulty);
        if (Difficulty != prev)
        {
            OnDifficultyChanged?.Invoke(prev, Difficulty);
        }
    }

    private void OnEnable()
    {
        WaveSystem.OnAliveCountChanged += HandleAliveCountChanged;
        HpSystem.OnDamageApplied += HandleDamageApplied;
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        WaveSystem.OnAliveCountChanged -= HandleAliveCountChanged;
        HpSystem.OnDamageApplied -= HandleDamageApplied;
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>Intermission に入った瞬間に1回だけ評価する。</summary>
    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.Intermission)
        {
            EvaluateOnIntermission();
        }
    }

    private void HandleAliveCountChanged(int aliveCount)
    {
        if (Stats.PeakAlive < aliveCount)
        {
            Stats.PeakAlive = aliveCount;
        }
    }

    private void Awake()
    {
        Difficulty = Mathf.Clamp(_initialDifficulty, MinDifficulty, MaxDifficulty);
    }

    private void HandleDamageApplied(float amount)
    {
        _stats.DamageTakenCount++;
    }

    /// <summary>1ステージで動かすのは ±1 まで。急変は体験として破綻し、原因の切り分けもできなくなる。</summary>
    private int Evaluate(StageStats s)
    {
        int delta = 0;

        if (s.DamageTakenCount == 0)
            delta++; // 無傷
        if (s.KillRatio >= 0.95f)
            delta++; // ほぼ全滅させた
        if (s.AvgAliveSeconds > 0f && s.AvgAliveSeconds <= _fastSeconds)
            delta++; // 処理が速い

        if (s.DamageTakenCount >= _manyHits)
            delta--; // 被弾が多い
        if (s.KillRatio <= 0.5f)
            delta--; // 半分も倒せていない
        if (s.PeakAlive >= _overwhelmed)
            delta--; // 押し負けている

        return Mathf.Clamp(delta, -1, +1);
    }
}
