using UnityEngine;

/// <summary>
/// 剣（このコンポーネントを付けた GameObject）を、右手コントローラーの位置・向きに追従させる。
///
/// 仕組み:
///   - シーン内の OVRCameraRig を実行時に探し、その rightHandAnchor（右手コントローラーの姿勢）を取得する。
///   - 毎フレーム、剣のワールド姿勢を「アンカーの姿勢 × オフセット」に合わせる。
///   - 親子付け（Transform の parent 変更）はしないので、剣自身のスケールはそのまま保たれる。
///
/// なぜ親子付けではなく追従スクリプトなのか:
///   - OVRCameraRig はプレハブなので、シーン側からその子（rightHandAnchor）へ親子付けの参照を張るのは壊れやすい。
///   - 実行時に API（OVRCameraRig.rightHandAnchor）で取得すれば、シーンの参照設定なしで確実に動く。
///
/// セットアップ:
///   - 剣に SwordCutter（切断）が付いていること。
///   - シーンに OVRCameraRig が 1 つ存在すること（頭部トラッキングと同じリグ）。
///   - handAnchor を手動指定したい場合のみインスペクターで設定（未指定なら自動取得）。
/// </summary>
[DisallowMultipleComponent]
public class RightHandSwordFollower : MonoBehaviour
{
    [Header("追従先")]
    [Tooltip("追従する手のアンカー。未指定ならシーンの OVRCameraRig.rightHandAnchor を自動取得。")]
    public Transform handAnchor;

    [Header("オフセット（手のローカル空間）")]
    [Tooltip("手を基準にした位置オフセット。剣を握り位置から前や上にずらすときに使う。")]
    public Vector3 positionOffset = Vector3.zero;

    [Tooltip(
        "手を基準にした回転オフセット（オイラー角）。刃の長辺(Y)を手の前方へ向けるため既定は (90,0,0)。"
    )]
    public Vector3 rotationOffset = new Vector3(90f, 0f, 0f);

    void Start()
    {
        if (handAnchor == null)
        {
            var rig = FindObjectOfType<OVRCameraRig>();
            if (rig != null)
                handAnchor = rig.rightHandAnchor;
        }

        if (handAnchor == null)
            Debug.LogWarning(
                "[RightHandSwordFollower] OVRCameraRig / rightHandAnchor が見つかりません。シーンに OVRCameraRig を配置してください。",
                this
            );
    }

    // 描画直前（全 Update 後）に姿勢を合わせることで、コントローラーの最新姿勢に追従させる。
    void LateUpdate()
    {
        if (handAnchor == null)
            return;

        Quaternion offsetRot = Quaternion.Euler(rotationOffset);
        transform.rotation = handAnchor.rotation * offsetRot;
        transform.position = handAnchor.position + handAnchor.rotation * positionOffset;
    }
}
