using UnityEngine;

/// <summary>
/// HudPanel を視界追従アンカーに貼り付ける（#52 #53 共通）。
///
/// ★追従処理はこのクラスだけが持つ。HpBarUI / スコア表示はそれぞれ「描くだけ」にする。
///   同じ追従処理を各 UI クラスが持つと、パネルの中で表示ごとに位置がズレる。
///
/// ★LateUpdate で読む。登録側（PlayerRig の HudFollower）は Update で登録する約束
///   （PlayerHudRegistry のコメント参照）。
/// </summary>
public sealed class HudPanelAnchor : MonoBehaviour
{
    [Header("どのアンカーに貼るか")]
    [SerializeField]
    private HudAnchorId _anchor = HudAnchorId.Panel;

    private void LateUpdate()
    {
        // 取れなければ何もしない＝シーンに置いたままの位置に留まる。
        // PlayerRig が無い Sandbox でも単体で見た目を確認できる（鉄則：空なら何もしない）。
        if (PlayerHudRegistry.TryGet(_anchor, out Pose pose))
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
        }
    }
}
