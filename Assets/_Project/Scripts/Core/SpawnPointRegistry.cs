using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stage が置く「敵の湧き場所の印」が満たす契約。
/// 実体は Stage 側の SpawnPoint（MonoBehaviour・#35）で、これを実装する。
/// Core が Stage の型名を書かないようにするためのインターフェース。
/// </summary>
public interface ISpawnPoint
{
    /// <summary>どの増援ラインに対応する湧き場所か。ライン1本 ＝ 1ウェーブ ＝ 複数の SpawnPoint。</summary>
    int WaveId { get; }

    /// <summary>この難易度未満では使われない（高難易度でだけ開く湧き場所・#64）。</summary>
    int MinDifficulty { get; }

    /// <summary>生成位置と向き。</summary>
    Transform Transform { get; }
}

/// <summary>
/// 湧き場所の自己登録型レジストリ。Stage の印が Awake で名乗り、Enemy 側が Start 以降に読む。
/// 鉄則：0件のときは空を返すだけで、例外を投げない（Sandbox で Stage が無くても動く）。
/// </summary>
public static class SpawnPointRegistry
{
    private static readonly List<ISpawnPoint> _points = new List<ISpawnPoint>();
    private static readonly List<ISpawnPoint> _buffer = new List<ISpawnPoint>();

    public static void Register(ISpawnPoint point)
    {
        if (point == null || _points.Contains(point))
        {
            return;
        }

        _points.Add(point);
    }

    public static void Unregister(ISpawnPoint point)
    {
        _points.Remove(point);
    }

    /// <summary>
    /// 該当ウェーブの湧き場所を返す。戻り値は次の呼び出しで再利用されるので、その場で使い切ること。
    /// 0件なら空。呼ぶ側は foreach するだけでよい。
    /// </summary>
    public static IReadOnlyList<ISpawnPoint> GetByWave(int waveId)
    {
        _buffer.Clear();
        for (int i = 0; i < _points.Count; i++)
        {
            if (_points[i] != null && _points[i].WaveId == waveId)
            {
                _buffer.Add(_points[i]);
            }
        }

        return _buffer;
    }
}
