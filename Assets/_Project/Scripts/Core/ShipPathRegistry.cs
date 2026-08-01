using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 1ステージぶんの経路。船はこれを1つ受け取って走るだけで、ラインやゴールの存在を知らない。
/// 経路をステージ単位で区切るので、ステージが3つでも5つでも ShipMover のコードは変わらない。
/// </summary>
public sealed class ShipPathSegment
{
    /// <summary>経路の通過点（位置と向き）。Stage 側の Waypoint から作って渡す。</summary>
    public readonly Pose[] Points;

    /// <summary>経路全体の走破時間（秒）。船は敵の残存数を見ずにこの時間で走り切る。</summary>
    public readonly float Duration;

    public ShipPathSegment(Pose[] points, float duration)
    {
        Points = points;
        Duration = duration;
    }
}

/// <summary>
/// ステージごとの経路の自己登録型レジストリ。Stage の ShipPath が Awake で名乗る。
/// 鉄則：登録が無ければ null を返す。読む側は null なら「動かない」だけにする。
/// </summary>
public static class ShipPathRegistry
{
    private static readonly Dictionary<int, ShipPathSegment> _segments =
        new Dictionary<int, ShipPathSegment>();

    public static void Register(int stageId, ShipPathSegment segment)
    {
        if (segment == null)
        {
            return;
        }

        _segments[stageId] = segment;
    }

    public static void Unregister(int stageId)
    {
        _segments.Remove(stageId);
    }

    /// <summary>該当ステージの経路。無ければ null（Sandbox で Stage が無くても落ちない）。</summary>
    public static ShipPathSegment GetSegment(int stageId)
    {
        return _segments.TryGetValue(stageId, out var segment) ? segment : null;
    }
}
