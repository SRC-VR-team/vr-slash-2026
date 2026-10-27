using System.Collections.Generic;
using UnityEngine;

public sealed class EnemySpawner : MonoBehaviour
{
    [SerializeField]
    private EnemyHealth _enemyPrefab;

    [SerializeField]
    private float _spawnRadius;

    [SerializeField]
    private DifficultyTable _table;

    private List<EnemyHealth> _alive = new List<EnemyHealth>();

    private readonly Dictionary<int, int> _waveAlive = new Dictionary<int, int>();

    private void OnEnable()
    {
        WaveSystem.OnWaveStarted += Spawn;
        PhaseManager.OnPhaseChanged += HandleChangePhase;
    }

    private void OnDisable()
    {
        WaveSystem.OnWaveStarted -= Spawn;
        PhaseManager.OnPhaseChanged -= HandleChangePhase;
    }

    private void Spawn(int waveId)
    {
        int spawned = 0;
        IReadOnlyList<ISpawnPoint> points = SpawnPointRegistry.GetByWave(waveId);
        foreach (ISpawnPoint point in points)
        {
            if (point.MinDifficulty > GameManager.Instance?.Difficulty)
                continue;
            // 1か所から出るのは1体か2体。2体目は難易度ごとの確率で抽選し、湧き場所ごとに振り直す。
            int enemies = 1;
            if (
                _table != null
                && GameManager.Instance != null
                && Random.value < _table.Get(GameManager.Instance.Difficulty).SecondEnemyChance
            )
                enemies = 2;
            for (int i = 0; i < enemies; i++)
            {
                Vector3 offset = Random.insideUnitCircle * _spawnRadius;
                Vector3 pos = point.Transform.position + new Vector3(offset.x, 0, offset.y);
                EnemyHealth eh = Instantiate(_enemyPrefab, pos, point.Transform.rotation);
                _alive.Add(eh);
                eh.Bind(this, waveId);
                spawned++;
            }
        }
        _waveAlive[waveId] = _waveAlive.GetValueOrDefault(waveId) + spawned;
        GameManager.Instance?.ReportEnemiesSpawned(spawned);
    }

    private void HandleChangePhase(GamePhase prev, GamePhase next)
    {
        // ★GameOver の間は敵を残して動かし続ける。ノイズが視界を覆い尽くした後の Title で消す（#188）。
        if (next != GamePhase.InStage && next != GamePhase.GameOver)
        {
            DespawnAll();
        }
    }

    public void NotifyDead(EnemyHealth eh, int waveId)
    {
        _alive.Remove(eh);
        if (!_waveAlive.TryGetValue(waveId, out var n))
            return;
        _waveAlive[waveId] = --n;
        if (n == 0)
            GameManager.Instance?.ReportWaveCleared(waveId);
    }

    private void DespawnAll()
    {
        foreach (EnemyHealth eh in _alive)
        {
            if (eh != null)
            {
                eh.DespawnSilently();
            }
        }
        _alive.Clear();
        _waveAlive.Clear();
    }
}
