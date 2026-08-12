using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 船に追従して表示するものの取り付け位置。船は1つなので stageId は不要。
/// PlayerRig の ShipAnchor が Awake で登録し、UI 側が読む。
/// </summary>
public enum ShipAnchorId
{
    /// <summary>HUD（HP・スコア・コンボ）の貼り付け面（#52 #53）。</summary>
    Console,

    /// <summary>結果パネルの位置（#54）。</summary>
    ResultPanel,

    /// <summary>脅威インジケーターのリング配置基準（#98）。</summary>
    ThreatRing,
}

/// <summary>
/// 船に追従表示する物の取り付け位置レジストリ。PlayerRig の ShipAnchor が Awake で名乗る。
/// 鉄則：取れなければ false を返すだけ。読む側はフォールバック位置で動く。
///
/// ★ヒント：StageAnchorRegistry（改修前）とまったく同じ形。ShipAnchorId → Pose を辞書に入れるだけ。
/// </summary>
public static class ShipAnchorRegistry
{
    private static readonly Dictionary<ShipAnchorId, Pose> _anchors =
        new Dictionary<ShipAnchorId, Pose>();

    public static void Register(ShipAnchorId id, Pose pose)
    {
        // TODO: _anchors に id → pose を登録する
        _anchors[id] = pose;
    }

    public static void Unregister(ShipAnchorId id)
    {
        // TODO: _anchors から id を消す
        _anchors.Remove(id);
    }

    public static bool TryGet(ShipAnchorId id, out Pose pose)
    {
        return _anchors.TryGetValue(id, out pose);
    }
}
