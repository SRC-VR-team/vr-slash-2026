using UnityEngine;

/// <summary>
/// 視界追従 HUD の取り付け位置を作る（PlayerRig 側・#52 #53 #98）。
/// このコンポーネントを付けた<b>空 GameObject 自身</b>が、頭の前方に遅延追従するアンカーになる。
/// UI 側は PlayerRig を開かず、PlayerHudRegistry からこの姿勢を読む（§3.3）。
///
/// ★CenterEyeAnchor の子にしないこと。
///   子にすると剛体で頭に固定され、網膜上で動かない物体ができて酔いの原因になる。
///   ここが計算するのは「頭を追いかけるが、少し遅れて追いつく」姿勢。
///
/// ★遅延追従（デッドゾーン＋補間）の狙い
///   ・頭を少し振っただけでは動かない  → 空間に置かれた板として振る舞う
///   ・大きく振り向いたときだけ追いつく → 見失わない
///
/// ★登録は Update、読むのは LateUpdate（PlayerHudRegistry の約束）。
///   Unity は全 Update を回してから LateUpdate を回すので、この順なら必ず同じフレームの値が読める。
/// </summary>
public sealed class HudFollower : MonoBehaviour
{
    [Header("どのアンカーとして名乗るか")]
    [SerializeField]
    private HudAnchorId _anchorId = HudAnchorId.Panel;

    [Header("頭。未設定なら PlayerRegistry.Head を使う")]
    [SerializeField]
    private Transform _head;

    [Header("頭からの距離（m）。★HMD の焦点距離の都合で 1.2〜2.0 に収める")]
    [SerializeField]
    private float _distance = 1.5f;

    [Header("見下ろす角度（度）。正で下。視界の正面を塞がないための下げ幅")]
    [SerializeField]
    private float _pitchDegrees = 12f;

    [Header("この角度まで頭を振っても動かない（度）")]
    [SerializeField]
    private float _deadZoneDegrees = 25f;

    [Header("追いつくのにかける時間（秒）。小さいほど機敏で、酔いには不利")]
    [SerializeField]
    private float _followSeconds = 0.4f;

    /// <summary>いまアンカーが向いている方位（度）。頭の方位とは別に持つ。</summary>
    private float _yaw;

    /// <summary>デッドゾーンを超えて、追いつく途中か。</summary>
    private bool _catchingUp;

    private float _yawVelocity;

    private bool _initialized;

    private void OnDisable()
    {
        // ★消えるときは名乗りを取り下げる。残すと UI が古い位置に貼り付いたままになる。
        PlayerHudRegistry.Unregister(_anchorId);
        _initialized = false;
    }

    private void Update()
    {
        Transform head = _head != null ? _head : PlayerRegistry.Head;
        if (head == null)
        {
            return; // 頭が居なければ何もしない。UI 側は TryGet が false でその場に留まる
        }

        float headYaw = YawOf(head.forward);

        // ★初回は頭の方位にそろえる。0 から始めると、Play した瞬間に HUD が正面へ回り込んでくる。
        if (!_initialized)
        {
            _yaw = headYaw;
            _catchingUp = false;
            _yawVelocity = 0f;
            _initialized = true;
        }

        UpdateYaw(headYaw);

        // 位置は頭に素直に追従させ、向きだけ遅延させる。
        // 平行移動は酔いに効かない（船の上でプレイヤーはほとんど動かない）。
        Quaternion rot = Quaternion.Euler(_pitchDegrees, _yaw, 0f);
        Vector3 pos = head.position + rot * Vector3.forward * _distance;

        transform.SetPositionAndRotation(pos, rot);

        // ★アンカーの +Z はプレイヤーから見て「奥向き」。
        //   板が裏を向いていたら、HudPanel の中で子を 180° 回して合わせる（契約はここで固定する）。
        PlayerHudRegistry.Register(_anchorId, new Pose(pos, rot));
    }

    /// <summary>
    /// デッドゾーンを超えたら追従を始め、追いついたらまた止まる。
    /// ★止まる判定を入れないと、SmoothDamp が永久に微小追従を続けて「常に少し動いている」状態になる。
    /// </summary>
    private void UpdateYaw(float headYaw)
    {
        float diff = Mathf.Abs(Mathf.DeltaAngle(_yaw, headYaw));

        if (!_catchingUp && diff > _deadZoneDegrees)
        {
            _catchingUp = true;
        }

        if (!_catchingUp)
        {
            return;
        }

        _yaw = Mathf.SmoothDampAngle(_yaw, headYaw, ref _yawVelocity, _followSeconds);

        if (Mathf.Abs(Mathf.DeltaAngle(_yaw, headYaw)) < 0.5f)
        {
            _catchingUp = false;
            _yawVelocity = 0f;
        }
    }

    /// <summary>水平面での方位（度）。上下の首振りで HUD が上下しないよう Y 成分を捨てる。</summary>
    private static float YawOf(Vector3 forward)
    {
        return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, 0.1f);
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.3f);
    }
}
