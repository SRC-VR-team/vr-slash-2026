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

    /// <summary>
    /// Dock の操作パネルを出す位置（#54）。
    ///
    /// ★Dock とは別に用意する。Dock は「船が停まる位置」で ShipMover が読むので、
    ///   パネルが同じ点を読むとプレイヤーの中にボタンが埋まる。
    ///   船から手が届く前方に、少し離して置くこと。
    ///
    /// ★列挙は必ず末尾に足す。途中に挿入すると既存の Prefab に保存済みの _id が全部ずれる。
    /// </summary>
    DockPanel,

    /// <summary>
    /// Title（Dock）で出すスコアボードの位置（#193）。
    ///
    /// ★DockPanel とは別に用意する。同じ点だとボタンとスコアボードが重なる。
    ///   Dock の周りで、船の前方から見て操作パネルの横に置くこと。
    /// </summary>
    Scoreboard,
}

/// <summary>
/// 印の自己登録型レジストリ。Stage の StageAnchor が Awake で名乗る。
/// 鉄則：取れなければ false を返すだけ。読む側はフォールバック位置で動く。
///
/// ★改修：3チャンク常駐（#60）なので UpgradeGate が同時に3つ存在する。
///   鍵を (StageAnchorId, int stageId) の複合キーにして、今のステージのアンカーを引けるようにする。
///   Dock はチャンクに属さないので stageId = 0 で登録する。
///
/// ★ヒント：C# のタプルはそのまま Dictionary の鍵にできる（下の _anchors を参照）。
///   TryGet は _anchors.TryGetValue((id, stageId), out pose) を返すだけ。
/// </summary>
public static class StageAnchorRegistry
{
    private static readonly Dictionary<(StageAnchorId id, int stageId), Pose> _anchors =
        new Dictionary<(StageAnchorId, int), Pose>();

    public static void Register(StageAnchorId id, int stageId, Pose pose)
    {
        // TODO: _anchors に (id, stageId) → pose を登録する
        _anchors[(id, stageId)] = pose;
    }

    public static void Unregister(StageAnchorId id, int stageId)
    {
        // TODO: _anchors から (id, stageId) を消す
        _anchors.Remove((id, stageId));
    }

    public static bool TryGet(StageAnchorId id, int stageId, out Pose pose)
    {
        // TODO: _anchors.TryGetValue((id, stageId), out pose) を返す
        return _anchors.TryGetValue((id, stageId), out pose);
    }
}
