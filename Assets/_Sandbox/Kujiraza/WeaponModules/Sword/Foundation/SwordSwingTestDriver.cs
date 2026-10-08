using UnityEngine;

/// <summary>
/// #150 の検証用に、右手アンカーを決まった弧に沿って動かす。Sandbox 専用でゲーム本体は使わない。
///
/// PlayerRig の Sword は RightHandAnchor の子なので、アンカーの姿勢がそのまま剣の姿勢になる。
/// 計測（Temp/AgentVerify/results/SwordAxes.json）から、アンカーの
///   up      = 刃の伸びている向き（刃元 → 刃先）
///   forward = 刃が進む向き（切れ味の出る向き。SwordWeapon が Tip.forward として見ている軸）
///   right   = 刃の平たい面の法線
/// だった。だから「right まわりに回す」と刃先は切れ味の向きへ動く。
/// 縦・横・斜めの違いは基準の姿勢（剣の持ち方）で作り、振りの軸はいつも平たい面の法線にする。
///
/// フリーモード（<see cref="FreeMode"/>）では、決まった弧の代わりにマウスで剣を動かす。
///   左ドラッグ = 刃先がカーソルを追う（手を中心に回す。速く払えば振り、ゆっくりなら振りにならない）
///   ホイール   = 刃の向きのまま、刃筋（切れ味の向き）をひねる
///   刃筋追従   = 有効なら、ドラッグ中は刃筋を動かす向きへ自動でひねる（平たい面で払いたいときは無効にする）
/// 姿勢を書くのはどちらのモードでも <see cref="ApplyPose"/> だけなので、2つが同時に書き込むことはない。
/// </summary>
[DefaultExecutionOrder(-200)]
public sealed class SwordSwingTestDriver : MonoBehaviour
{
    public enum SwingPattern
    {
        /// <summary>横。刃を前へ向けて、縦軸まわりに振る。</summary>
        Horizontal,

        /// <summary>縦。刃を上へ立てて、前へ振り下ろす。</summary>
        Vertical,

        /// <summary>斜め。刃を45度倒して、同じ向きへ振る。</summary>
        Diagonal,

        /// <summary>逆方向。縦と同じ持ち方で、逆へ振る。</summary>
        Reverse,

        /// <summary>ゆっくり。速さがしきい値に届かない振り。</summary>
        Slow,

        /// <summary>静止。動かさない。</summary>
        Static,
    }

    [SerializeField]
    private OVRCameraRig _rig;

    [Tooltip("手（刃元が回る中心）の、船（trackingSpace）から見た位置")]
    [SerializeField]
    private Vector3 _handPosition = new Vector3(0f, 1.15f, 0.3f);

    [Tooltip("振りの角度（度）。−半分から＋半分まで動かす")]
    [SerializeField]
    private float _swingDegrees = 90f;

    [Tooltip("速い振りの所要秒")]
    [SerializeField, Min(0.01f)]
    private float _fastSeconds = 0.25f;

    [Tooltip("ゆっくりな振りの所要秒")]
    [SerializeField, Min(0.01f)]
    private float _slowSeconds = 2f;

    [Tooltip("振り終わりから次を始めるまでの休み")]
    [SerializeField, Min(0f)]
    private float _restSeconds = 0.35f;

    [Header("フリーモード（マウス）")]
    [Tooltip("マウスの向きを決めるカメラ。未設定なら Camera.main")]
    [SerializeField]
    private Camera _viewCamera;

    [Tooltip("刃先。カーソルを追わせる点と、手からの距離に使う。未設定なら計測値（手の up 方向 0.94 m）")]
    [SerializeField]
    private Transform _bladeTip;

    [Tooltip("ホイール1目盛りでひねる角度（度）")]
    [SerializeField]
    private float _freeRollDegreesPerNotch = 15f;

    [Tooltip("ドラッグ中、刃筋を動かす向きへ自動でひねる")]
    [SerializeField]
    private bool _freeEdgeFollow = true;

    private float _elapsed;
    private float _restTimer;
    private float _angle;
    private bool _swingQueued;
    private Quaternion _poseRotation = Quaternion.identity;
    private Motion _motion = Motion.Idle;
    private bool _freeMode;
    private Quaternion _freeRotation = Quaternion.identity;
    private Vector3 _lastCursorDirection;
    private bool _hasLastCursorDirection;

    /// <summary>手の動きの段階。姿勢を飛ばすフレームを「振り」と数えさせないために分けている。</summary>
    private enum Motion
    {
        /// <summary>始点で待っている。</summary>
        Idle,

        /// <summary>振り抜いたあと、終点で止まっている。</summary>
        Holding,

        /// <summary>振っている最中。</summary>
        Swinging,

        /// <summary>始点へ戻す1フレーム。このフレームだけ姿勢が飛ぶ。</summary>
        SnapBack,
    }

    /// <summary>マウスで剣を動かすフリーモードか。</summary>
    public bool FreeMode => _freeMode;

    /// <summary>フリーモードで、ドラッグ中に刃筋を動かす向きへ自動でひねるか。</summary>
    public bool FreeEdgeFollow => _freeEdgeFollow;

    /// <summary>いまの振り方。</summary>
    public SwingPattern Pattern { get; private set; } = SwingPattern.Vertical;

    /// <summary>刃元が回る中心（手）の、船から見た位置。</summary>
    public Vector3 HandPosition => _handPosition;

    /// <summary>刃元が回る中心（手）のワールド位置。船が動くと一緒に動く。</summary>
    public Vector3 PivotWorldPosition
    {
        get
        {
            if (_rig != null && _rig.rightHandAnchor != null)
                return _rig.rightHandAnchor.position;

            return _handPosition;
        }
    }

    /// <summary>船側の基準（trackingSpace）。エフェクトや的をここへぶら下げる。</summary>
    public Transform MotionReference => _rig != null ? _rig.trackingSpace : null;

    /// <summary>いま振っている最中か。</summary>
    public bool IsSwinging => _motion == Motion.Swinging;

    /// <summary>振り始めの角度（休んでいるときの姿勢）。</summary>
    private float RestAngle => -_swingDegrees * 0.5f * SwingSign;

    /// <summary>振り方ごとの基準の姿勢。</summary>
    public Quaternion BaseRotation
    {
        get
        {
            switch (Pattern)
            {
                case SwingPattern.Horizontal:
                    // 刃（アンカー up）を前へ向け、切れ味（アンカー forward）を真横へ。軸は上（+Y）。
                    return Quaternion.LookRotation(Vector3.right, Vector3.forward);

                case SwingPattern.Diagonal:
                    // 刃を45度倒すと、切れ味は前のままなので斜めの振りになる。
                    return Quaternion.AngleAxis(45f, Vector3.forward);

                default:
                    // 刃を上へ立て、切れ味は前。軸は真横（+X）。
                    return Quaternion.identity;
            }
        }
    }

    /// <summary>振りの回転軸（刃の平たい面の法線）。</summary>
    public Vector3 SwingAxis => BaseRotation * Vector3.right;

    /// <summary>刃が進む向き（切れ味の出る向き）。</summary>
    public Vector3 SwingDirection => BaseRotation * Vector3.forward;

    /// <summary>刃の伸びている向き（刃元 → 刃先）。</summary>
    public Vector3 BladeDirection => BaseRotation * Vector3.up;

    /// <summary>振り抜く向きの符号。逆方向のときだけ -1。</summary>
    private float SwingSign => Pattern == SwingPattern.Reverse ? -1f : 1f;

    public void SetPattern(SwingPattern pattern)
    {
        Pattern = pattern;
    }

    /// <summary>次の休みのあとに1回振る。</summary>
    public void RequestSwing()
    {
        _swingQueued = true;
    }

    /// <summary>
    /// フリーモードを切り替える。入るときはいまの姿勢から始め、出るときは決まった弧の始点で待つ。
    /// 出る瞬間は姿勢が1フレームで飛ぶが、次のフレームは静止するので振りとは数えられない。
    /// </summary>
    public void SetFreeMode(bool enabled)
    {
        if (_freeMode == enabled)
            return;

        _freeMode = enabled;
        if (enabled)
        {
            _freeRotation = _poseRotation;
            return;
        }

        _swingQueued = false;
        _motion = Motion.Idle;
    }

    /// <summary>フリーモードの刃筋追従を切り替える。</summary>
    public void SetFreeEdgeFollow(bool enabled)
    {
        _freeEdgeFollow = enabled;
    }

    /// <summary>フリーモードの姿勢を、いまの振り方の始点へ戻す。</summary>
    public void ResetFreePose()
    {
        _freeRotation = Quaternion.AngleAxis(RestAngle, SwingAxis) * BaseRotation;
    }

    /// <summary>フリーモードで、カーソルを追わせる刃先。</summary>
    public void SetBladeTip(Transform bladeTip)
    {
        _bladeTip = bladeTip;
    }

    /// <summary>フリーモードのマウスの向きを決めるカメラ。</summary>
    public void SetViewCamera(Camera viewCamera)
    {
        _viewCamera = viewCamera;
    }

    /// <summary>いますぐ振り始める（休みを待たない）。</summary>
    public void RequestSwingImmediate()
    {
        _swingQueued = true;
        _restTimer = 0f;
    }

    private void OnEnable()
    {
        ResolveRig();
        if (_rig != null)
            _rig.UpdatedAnchors += HandleUpdatedAnchors;
    }

    private void OnDisable()
    {
        if (_rig != null)
            _rig.UpdatedAnchors -= HandleUpdatedAnchors;
    }

    private void Update()
    {
        if (_freeMode)
        {
            UpdateFreeMode();
            _poseRotation = _freeRotation;
            return;
        }

        float deltaTime = Time.deltaTime;
        switch (_motion)
        {
            case Motion.Swinging:
                _elapsed += deltaTime;
                float duration = Pattern == SwingPattern.Slow ? _slowSeconds : _fastSeconds;
                float progress = Mathf.Clamp01(_elapsed / duration);
                float half = _swingDegrees * 0.5f;
                _angle = Mathf.Lerp(-half, half, progress) * SwingSign;
                if (progress >= 1f)
                {
                    // 終点で止める。止まっている間に検出側が「振り終わり」を確定できる。
                    _restTimer = _restSeconds;
                    _motion = Motion.Holding;
                }
                break;

            case Motion.Holding:
                _restTimer -= deltaTime;
                if (_swingQueued && _restTimer <= 0f)
                    _motion = Motion.SnapBack;
                break;

            case Motion.SnapBack:
                // 始点へ戻す1フレーム。次フレームは静止するので、この飛びは振りと数えられない。
                _angle = RestAngle;
                _motion = Motion.Idle;
                break;

            default:
                // 休んでいるときは「振り始めの角度」で待つ。開始時に姿勢が飛ばないようにする。
                _angle = RestAngle;
                if (_swingQueued && Pattern != SwingPattern.Static)
                {
                    _swingQueued = false;
                    _elapsed = 0f;
                    _motion = Motion.Swinging;
                }
                break;
        }

        _poseRotation = Quaternion.AngleAxis(_angle, SwingAxis) * BaseRotation;
    }

    /// <summary>
    /// マウスの入力を手の姿勢へ変える。姿勢は船（trackingSpace）から見た回転で持つ。
    /// ドラッグ中は刃先がカーソルを追う。カーソルを通る視線と「手を中心に刃先までの距離を半径とする球」の
    /// 交点（カメラから見て奥側）へ刃先を向ける。視線が球を外れたときは球の縁へ寄せる。
    /// 刃は最小の回転で向け直すので、刃筋は追従を切っていれば元のまま残る。
    /// </summary>
    private void UpdateFreeMode()
    {
        // ひねりは「手 → 刃先」の軸まわりにする。手の up は刃先から少しずれているので、
        // up まわりにひねると刃先が動き、次のフレームで向け直す → またひねる、と回り続けてしまう。
        Vector3 tipLocalDirection = TipLocalDirection(out float radius);

        float wheel = Input.mouseScrollDelta.y;
        if (!Mathf.Approximately(wheel, 0f))
        {
            Vector3 tipAxis = _freeRotation * tipLocalDirection;
            _freeRotation = Quaternion.AngleAxis(wheel * _freeRollDegreesPerNotch, tipAxis) * _freeRotation;
        }

        if (!Input.GetMouseButton(0))
        {
            _hasLastCursorDirection = false;
            return;
        }

        Camera viewCamera = ResolveViewCamera();
        if (viewCamera == null)
            return;

        Ray ray = viewCamera.ScreenPointToRay(Input.mousePosition);
        Transform space = MotionReference;
        Vector3 origin = space != null ? space.InverseTransformPoint(ray.origin) : ray.origin;
        Vector3 direction = (space != null ? space.InverseTransformDirection(ray.direction) : ray.direction).normalized;

        Vector3 target = PointOnTipSphere(origin, direction, _handPosition, radius);
        Vector3 desired = target - _handPosition;
        if (desired.sqrMagnitude <= 0.000001f)
            return;
        desired.Normalize();

        Vector3 current = _freeRotation * tipLocalDirection;
        if (Vector3.Angle(current, desired) >= 0.05f)
            _freeRotation = Quaternion.FromToRotation(current, desired) * _freeRotation;

        // 刃筋は「カーソルが動いた向き」へだけ合わせる。カーソルが止まっていればひねらない。
        bool cursorMoved = _hasLastCursorDirection && Vector3.Angle(_lastCursorDirection, desired) >= 0.05f;
        if (_freeEdgeFollow && cursorMoved)
        {
            // 刃先の軸まわりにだけひねるので、刃先の位置は変わらない（ひねりが振りと数えられない）。
            Vector3 edge = Vector3.ProjectOnPlane(_freeRotation * Vector3.forward, desired);
            Vector3 motion = Vector3.ProjectOnPlane(desired - _lastCursorDirection, desired);
            if (edge.sqrMagnitude > 0.000001f && motion.sqrMagnitude > 0.000001f)
            {
                float twist = Vector3.SignedAngle(edge, motion, desired);
                _freeRotation = Quaternion.AngleAxis(twist, desired) * _freeRotation;
            }
        }

        _lastCursorDirection = desired;
        _hasLastCursorDirection = true;
    }

    /// <summary>
    /// 手から見た刃先の向き（手のローカル）と距離。刃先が分からなければ計測値（手の up、0.94 m）を使う。
    /// </summary>
    private Vector3 TipLocalDirection(out float radius)
    {
        Transform anchor = _rig != null ? _rig.rightHandAnchor : null;
        if (anchor != null && _bladeTip != null)
        {
            Vector3 local = anchor.InverseTransformPoint(_bladeTip.position);
            radius = local.magnitude;
            if (radius > 0.01f)
                return local / radius;
        }

        radius = 0.94f;
        return Vector3.up;
    }

    /// <summary>視線と球の、カメラから見て奥側の交点。外れたら視線に一番近い球の縁。</summary>
    private static Vector3 PointOnTipSphere(Vector3 origin, Vector3 direction, Vector3 center, float radius)
    {
        Vector3 toOrigin = origin - center;
        float b = Vector3.Dot(toOrigin, direction);
        float c = toOrigin.sqrMagnitude - radius * radius;
        float discriminant = b * b - c;
        if (discriminant >= 0f)
        {
            float far = -b + Mathf.Sqrt(discriminant);
            if (far >= 0f)
                return origin + direction * far;
        }

        Vector3 closest = origin + direction * Mathf.Max(0f, -b);
        Vector3 fromCenter = closest - center;
        return fromCenter.sqrMagnitude > 0.000001f
            ? center + fromCenter.normalized * radius
            : center + Vector3.up * radius;
    }

    private Camera ResolveViewCamera()
    {
        if (_viewCamera == null)
            _viewCamera = Camera.main;
        return _viewCamera;
    }

    private void LateUpdate()
    {
        // UpdatedAnchors が来ない環境（実機なしの Editor など）でも姿勢を保証する。
        ApplyPose();
    }

    private void HandleUpdatedAnchors(OVRCameraRig rig)
    {
        ApplyPose();
    }

    private void ApplyPose()
    {
        ResolveRig();
        if (_rig == null)
            return;

        Transform anchor = _rig.rightHandAnchor;
        if (anchor == null)
            return;

        // 手の姿勢は「船（trackingSpace）から見た姿勢」で入れる。
        // ワールドで入れると船が進んだときに剣だけ取り残され、船の移動を混ぜない検証にならない。
        if (anchor.parent == null)
        {
            anchor.SetPositionAndRotation(_handPosition, _poseRotation);
            return;
        }

        anchor.localPosition = _handPosition;
        anchor.localRotation = _poseRotation;
    }

    private void ResolveRig()
    {
        if (_rig == null)
            _rig = FindObjectOfType<OVRCameraRig>();
    }
}
