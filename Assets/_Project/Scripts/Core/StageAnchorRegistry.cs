using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ステージ上の「印」の種類。Stage が位置を決め、使う側が Registry 経由で自分を配置する。
/// これで他人の Prefab に自分の物を置きに行かずに済む（配置作業の依存が消える）。
/// </summary>
public enum StageAnchorId
{
    /// <summary>開始地点。Title のとき船が居る場所。操作パネルはここに自分を置く（#54）。</summary>
    Dock,

    /// <summary>通路のセキュリティゲート。強化選択パネルはここに自分を置く（#50）。</summary>
    UpgradeGate,
}

/// <summary>
/// 印の自己登録型レジストリ。Stage の StageAnchor が Awake で名乗る。
/// 鉄則：取れなければ false を返すだけ。読む側はフォールバック位置で動く。
/// </summary>
public static class StageAnchorRegistry
{
    private static readonly Dictionary<StageAnchorId, Pose> _anchors =
        new Dictionary<StageAnchorId, Pose>();

    public static void Register(StageAnchorId id, Pose pose)
    {
        _anchors[id] = pose;
    }

    public static void Unregister(StageAnchorId id)
    {
        _anchors.Remove(id);
    }

    public static bool TryGet(StageAnchorId id, out Pose pose)
    {
        return _anchors.TryGetValue(id, out pose);
    }
}
