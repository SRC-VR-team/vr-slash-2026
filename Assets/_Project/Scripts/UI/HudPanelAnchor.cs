using UnityEngine;

/// <summary>
/// HUD を頭に固定する（#52 #53 #98 共通）。
///
/// ★経緯（2026-09-04・実機で確認して確定）
///   ①船のコンソールに固定 → 戦闘中は船尾を向くので背中側に来て読めない
///   ②頭に遅延追従（デッドゾーン＋補間）→ 板が視界の中を滑るのが見えにくく、酔った
///   ③頭に完全固定（これ）→ 網膜上で一切動かないので、相対運動そのものが発生しない
///
///   遅延追従が酔うのは「視界の中で board だけがゆっくり動く」ためで、
///   デッドゾーンを広げても滑る瞬間は消えない。完全固定なら滑らない。
///   正面を向けば必ず同じ位置にある、という予測可能性も操作を楽にする。
///
/// ★追従処理はこのクラスだけが持つ。HpBarUI / ScoreUI / ThreatIndicator は「描くだけ」。
///
/// ★LateUpdate で行う。頭（CenterEyeAnchor）の姿勢が確定した後でないと1フレーム遅れる。
/// </summary>
public sealed class HudPanelAnchor : MonoBehaviour
{
    [Header("頭から見た位置（m）。z が前方、y が上下")]
    [SerializeField]
    private Vector3 _localPosition = new Vector3(0f, -0.28f, 1.3f);

    [Header("頭から見た傾き（度）。x を正にすると見下ろす向きに寝る")]
    [SerializeField]
    private Vector3 _localEuler = new Vector3(12f, 0f, 0f);

    private void LateUpdate()
    {
        // ★PlayerRig の中身は見ない。PlayerRegistry 越しに頭だけ受け取る（§3.3）。
        Transform head = PlayerRegistry.Head;
        if (head == null)
        {
            return; // 居なければ何もしない＝シーンに置いたままの位置に留まる（Sandbox 対応）
        }

        transform.SetPositionAndRotation(
            head.TransformPoint(_localPosition),
            head.rotation * Quaternion.Euler(_localEuler)
        );
    }
}
