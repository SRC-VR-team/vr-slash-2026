using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 視界に追従して表示するものの取り付け位置（2026-08-30 追加）。
///
/// ★船ではなく視界に追従させる理由：このゲームは<b>戦闘中ずっと船尾を向いている</b>
///   （敵は EnemyMotor が船の後ろ半周に取り付く・#44）。船に固定した計器盤は戦闘中ほぼ
///   背中側に来て読めない。
/// </summary>
public enum HudAnchorId
{
    /// <summary>HP・スコア・コンボの常設パネル（#52 #53）。</summary>
    Panel,

    /// <summary>脅威インジケーターの方位リング（#98）。中央は大きく空ける。</summary>
    Ring,
}

/// <summary>
/// 視界追従表示の取り付け位置レジストリ。PlayerRig の HudFollower が名乗り、UI 側が読む。
/// UI は PlayerRig を開かない（§3.3）。
/// 鉄則：取れなければ false を返すだけ。読む側はその場に留まる。
///
/// ★他の Registry と違い、<b>毎フレーム登録し直す</b>。
///   ここが持つのは「頭に追従して動き続ける位置」なので、Awake で1回名乗ると
///   1フレーム目の姿勢で固まる。
///
/// ★実行順の約束：<b>登録は Update、読むのは LateUpdate</b>。
///   Unity は全ての Update を回してから LateUpdate を回すので、この順なら必ず
///   同じフレームの値が読める。逆にすると1フレーム遅れ、頭を速く振ったときに HUD が遅れて揺れる。
/// </summary>
public static class PlayerHudRegistry
{
    private static readonly Dictionary<HudAnchorId, Pose> _anchors =
        new Dictionary<HudAnchorId, Pose>();

    public static void Register(HudAnchorId id, Pose pose)
    {
        _anchors[id] = pose;
    }

    public static void Unregister(HudAnchorId id)
    {
        _anchors.Remove(id);
    }

    public static bool TryGet(HudAnchorId id, out Pose pose)
    {
        return _anchors.TryGetValue(id, out pose);
    }
}
