using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/DifficultyTable")]
public class DifficultyTable : ScriptableObject
{
    [Serializable]
    public struct Row
    {
        [Range(0f, 1f)]
        public float SecondEnemyChance; // 1つの SpawnPoint から2体目が出る確率（0 なら必ず1体）
        public float EnemyHpMultiplier;
        public float ExpMultiplier;
    }

    [SerializeField]
    private Row[] _rows; // 要素数 7

    public Row Get(int difficulty)
    {
        if (_rows == null || _rows.Length < 7)
            return new Row
            {
                SecondEnemyChance = 0,
                EnemyHpMultiplier = 1,
                ExpMultiplier = 1,
            };
        return _rows[Mathf.Clamp(difficulty, 1, 7) - 1];
    }
}
