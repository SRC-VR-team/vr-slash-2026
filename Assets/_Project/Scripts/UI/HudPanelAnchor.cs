using UnityEngine;

/// <summary>
/// HUD を船に固定する（#52 #53 #98 → #208で頭固定から変更）。
///
/// ★経緯
///   ①船のコンソールに固定 → 2026-09-04時点では戦闘中に船尾を向くことがあり、
///     背中側に来て読めなかった（却下）。
///   ②頭に遅延追従（デッドゾーン＋補間）→ 板が視界の中を滑るのが見えにくく、酔った（却下）。
///   ③頭に完全固定 → 網膜上で動かないので酔いは防げたが、
///     頭を動かすたびにHP/スコア/コンボ表示も一緒について回るため、
///     見たいステージの場所がHUDに隠れてしまう問題が実機で分かった（#208）。
///   ④船に固定（これ）→ ①を却下した「船尾を向く」状況が無くなった
///     （ステージ設計上、常に船首側を向くようになったため）。頭を動かしてもHUDは
///     空間上の同じ場所に留まり、ステージを隠さない。
///
/// ★追従処理はこのクラスだけが持つ。HpBarUI / ScoreUI / ThreatIndicator は「描くだけ」。
///   ShipAnchorRegistry（Console）が無ければ、シーンに置いたままの位置に留まる（Sandbox対応）。
/// </summary>
public sealed class HudPanelAnchor : MonoBehaviour
{
    private void LateUpdate()
    {
        // ★PlayerRig の中身は見ない。ShipAnchorRegistry 越しに船のコンソール位置だけ受け取る（§3.3）。
        if (!ShipAnchorRegistry.TryGet(ShipAnchorId.Console, out Pose pose))
        {
            return; // 取れなければ何もしない＝シーンに置いたままの位置に留まる（Sandbox対応）
        }

        transform.SetPositionAndRotation(pose.position, pose.rotation);
    }
}
