using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/DifficultyTable")]
public class DifficultyTable : ScriptableObject
{
    [Serializable]
    public struct Row
    {
        public int ExtraEnemiesPerWave;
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
                ExtraEnemiesPerWave = 0,
                EnemyHpMultiplier = 1,
                ExpMultiplier = 1,
            };
        return _rows[Mathf.Clamp(difficulty, 1, 7) - 1];
    }
}
