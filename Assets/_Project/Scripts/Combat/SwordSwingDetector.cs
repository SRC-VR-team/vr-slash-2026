using System;
using UnityEngine;

/// <summary>
/// 剣の「振り」を検出してイベントにする（#150）。ダメージもエフェクトも購読側の仕事で、ここは振りだけを見る。
///
/// 見ているのは、刃先の速度を剣の決まった軸へ射影した値（m/s）。ただし速度は
/// <see cref="MotionReference"/>（船＝PlayerRig 側の Transform）に対する**相対速度**で測る。
/// ワールド速度のままだと ShipMover が PlayerRig ごと動かすぶんがそのまま乗り、
/// 刃を進行方向へ向けて持っているだけで振りと判定されてしまう（#150 レビュー指摘 A1）。
///
/// ゆっくり動かしたときに誤発火しないよう、次の5つで鈍らせている。
///   1. 速度は船に対する相対速度（船の移動を混ぜない）
///   2. 開始と終了で別のしきい値を使う（ヒステリシス）
///   3. 開始しきい値を _startFrameCount フレーム続けて初めて「振り始め」
///   4. 終了しきい値を _endFrameCount フレーム下回って初めて「振り終わり」
///   5. 「振り終わり」から _cooldownSeconds の間は次の「振り始め」を作らない
/// フェーズはこのクラスが見る。InStage 以外ではイベントを1つも出さない。
///
/// 刃筋は、刃先速度と剣のローカルな「峰→刃」方向の符号付き cos で判定する。
/// 速度も軸も同じ座標系へ移してから内積を取るので、基準が動いても・回っても比が崩れない。
/// </summary>
[DisallowMultipleComponent]
public sealed class SwordSwingDetector : MonoBehaviour
{
    /// <summary>峰→刃方向として使う剣のローカル軸。</summary>
    public enum EdgeAxis
    {
        Up,
        Right,
        Forward,
    }

    [Header("刃の2点（SwordWeapon と同じものを指す）")]
    [SerializeField]
    private Transform _bladeRoot;

    [SerializeField]
    private Transform _bladeTip;

    [Header("動きの基準（船の移動を振りに混ぜない）")]
    [Tooltip("この Transform に対する相対速度で振りを測る。未設定なら OVRCameraRig.trackingSpace を使う")]
    [SerializeField]
    private Transform _motionReference;

    [Header("刃筋（#150 レビュー対応）")]
    [Tooltip("峰→刃方向に対応する剣のローカル軸。モデルの向きに合わせてInspectorで調整する")]
    [SerializeField]
    private EdgeAxis _edgeAxis = EdgeAxis.Forward;

    [Tooltip("選んだ軸の符号。+1 はその軸方向、-1 は反対方向を峰→刃として扱う")]
    [SerializeField, Range(-1, 1)]
    private int _edgeAxisSign = 1;

    [Tooltip("速度と峰→刃方向の符号付き cos。-1 にすると刃筋判定を実質無効化する")]
    [SerializeField, Range(-1f, 1f)]
    private float _edgeAlignmentThreshold = 0.35f;

    [Header("速度しきい値（m/s）")]
    [Tooltip("この値を超えたら振り始めの候補にする")]
    [SerializeField]
    private float _startSpeedThreshold = 2f;

    [Tooltip("この値を下回ったら振り終わりの候補にする。開始より小さくして誤発火を防ぐ")]
    [SerializeField]
    private float _endSpeedThreshold = 1.2f;

    [Tooltip("振り始めと認めるまでに、開始しきい値を超え続けるフレーム数")]
    [SerializeField, Min(1)]
    private int _startFrameCount = 2;

    [Tooltip("振り終わりと認めるまでに、終了しきい値を下回り続けるフレーム数")]
    [SerializeField, Min(1)]
    private int _endFrameCount = 2;

    [Tooltip("振り終わりからこの秒数の間は次の振り始めを作らない")]
    [SerializeField, Min(0f)]
    private float _cooldownSeconds = 0.05f;

    /// <summary>振り始めに1回だけ。引数はそのフレームの刃。</summary>
    public event Action<SwordSwing> OnSwingStarted;

    /// <summary>振っている間、毎フレーム。開始したフレームも含む。</summary>
    public event Action<SwordSwing> OnSwingTick;

    /// <summary>振り終わりに1回だけ。当たった相手の記録を消す側が使う。</summary>
    public event Action OnSwingEnded;

    /// <summary>いま振っているか。</summary>
    public bool IsSwinging { get; private set; }
    public float EdgeAlignmentThreshold
    {
        get => _edgeAlignmentThreshold;
        set => _edgeAlignmentThreshold = Mathf.Clamp(value, -1f, 1f);
    }
    public Transform BladeRoot => _bladeRoot;
    public Transform BladeTip => _bladeTip;

    /// <summary>
    /// 振りの速さを測る基準（船＝PlayerRig 側の Transform）。
    /// 未設定なら OVRCameraRig の trackingSpace を探して使う。
    /// </summary>
    public Transform MotionReference
    {
        get
        {
            if (_motionReference != null)
                return _motionReference;

            OVRCameraRig rig = GetComponentInParent<OVRCameraRig>();
            if (rig != null && rig.trackingSpace != null)
                _motionReference = rig.trackingSpace;

            return _motionReference;
        }
    }

    private Vector3 _previousLocalTipPosition;
    private Vector3 _previousWorldTipPosition;
    private Vector3 _startCandidateTipPosition;
    private bool _hasPreviousTipPosition;
    private bool _hasStartCandidate;
    private int _startFrameStreak;
    private int _endFrameStreak;
    private int _edgeEndFrameStreak;
    private float _swingEndedAt = float.NegativeInfinity;
    private bool _isActive;

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        _isActive = GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        _isActive = false;
        ResetTracking();
        EndSwing();
    }

    private void HandlePhaseChanged(GamePhase previous, GamePhase next)
    {
        if (next == GamePhase.InStage)
        {
            _isActive = true;
            return;
        }

        _isActive = false;
        ResetTracking();
        EndSwing();
    }

    private void LateUpdate()
    {
        if (_bladeRoot == null || _bladeTip == null)
            return;

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        Transform reference = MotionReference;
        Vector3 tipPosition = _bladeTip.position;
        // 船の移動を振りに混ぜないため、速度は基準（船）のローカル座標で測る。
        Vector3 localTipPosition = reference != null
            ? reference.InverseTransformPoint(tipPosition)
            : tipPosition;

        if (!_hasPreviousTipPosition)
        {
            _previousLocalTipPosition = localTipPosition;
            _previousWorldTipPosition = tipPosition;
            _hasPreviousTipPosition = true;
            return;
        }

        Vector3 previousLocalTipPosition = _previousLocalTipPosition;
        Vector3 previousWorldTipPosition = _previousWorldTipPosition;
        _previousLocalTipPosition = localTipPosition;
        _previousWorldTipPosition = tipPosition;

        if (!_isActive)
        {
            // GameManager より先に有効化される並びもあるので、無効中はフェーズを見直す。
            _isActive = GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage;
            if (_isActive)
                return;
            _startFrameStreak = 0;
            _hasStartCandidate = false;
            EndSwing();
            return;
        }

        // 速度も軸も同じ座標系へ移してから内積を取る（基準が動いても回っても比が崩れない）。
        Vector3 localVelocity = (localTipPosition - previousLocalTipPosition) / deltaTime;
        float speed = localVelocity.magnitude;
        Vector3 worldEdgeDirection = EdgeDirection();
        Vector3 edgeDirection = reference != null
            ? reference.InverseTransformDirection(worldEdgeDirection)
            : worldEdgeDirection;
        float edgeAlignmentCos = speed > 0.0001f
            ? Vector3.Dot(localVelocity.normalized, edgeDirection)
            : -1f;
        bool edgeAligned =
            _edgeAlignmentThreshold < 0f
            || edgeAlignmentCos >= _edgeAlignmentThreshold;
        // エフェクトはワールドの向きを使うので、相対速度をワールドの向きへ戻しておく。
        Vector3 relativeWorldVelocity = reference != null
            ? reference.TransformVector(localVelocity)
            : localVelocity;

        bool startedThisFrame = false;
        if (!IsSwinging)
        {
            bool fastEnough =
                speed > _startSpeedThreshold
                && edgeAligned
                && Time.time - _swingEndedAt >= _cooldownSeconds;
            if (fastEnough)
            {
                if (!_hasStartCandidate)
                {
                    // しきい値を超えた最初のフレーム。この時点の「前のフレームの刃先」を覚えておき、
                    // 振り始めと認めたフレームで、超えていた間の移動をまとめて掃引する（指摘 A3）。
                    _startCandidateTipPosition = previousWorldTipPosition;
                    _hasStartCandidate = true;
                }

                _startFrameStreak++;
                if (_startFrameStreak >= _startFrameCount)
                {
                    _startFrameStreak = 0;
                    IsSwinging = true;
                    startedThisFrame = true;
                }
            }
            else
            {
                _startFrameStreak = 0;
                _hasStartCandidate = false;
            }
        }

        if (!IsSwinging)
            return;

        // 峰側へ戻るフレームでは掃引しない。ただし一時的な姿勢の揺れだけで
        // 振りを分断しないよう、速度の終了判定と同じように連続フレームで終了する。
        if (!edgeAligned)
        {
            _edgeEndFrameStreak++;
            if (_edgeEndFrameStreak >= _endFrameCount)
                EndSwing();
            return;
        }
        _edgeEndFrameStreak = 0;

        Vector3 sweepStart = startedThisFrame && _hasStartCandidate
            ? _startCandidateTipPosition
            : previousWorldTipPosition;
        if (startedThisFrame)
            _hasStartCandidate = false;

        var swing = new SwordSwing(
            _bladeRoot.position,
            tipPosition,
            sweepStart,
            relativeWorldVelocity,
            edgeAlignmentCos);

        if (startedThisFrame)
        {
            OnSwingStarted?.Invoke(swing);
        }

        // 開始したフレームも掃引する。しきい値を超えていた間の移動をまとめて掃引するため。
        OnSwingTick?.Invoke(swing);

        // 開始したフレームでは終了を見ない。同じフレームで開いて閉じるのを避ける。
        if (startedThisFrame)
            return;

        if (speed < _endSpeedThreshold)
        {
            _endFrameStreak++;
            if (_endFrameStreak >= _endFrameCount)
                EndSwing();
        }
        else
        {
            _endFrameStreak = 0;
        }
    }

    private void EndSwing()
    {
        bool wasSwinging = IsSwinging;
        IsSwinging = false;
        _startFrameStreak = 0;
        _endFrameStreak = 0;
        _edgeEndFrameStreak = 0;
        _hasStartCandidate = false;
        if (!wasSwinging)
            return;

        _swingEndedAt = Time.time;
        OnSwingEnded?.Invoke();
    }

    private void ResetTracking()
    {
        _hasPreviousTipPosition = false;
        _hasStartCandidate = false;
        _startFrameStreak = 0;
    }

    private Vector3 EdgeDirection()
    {
        Vector3 axis;
        switch (_edgeAxis)
        {
            case EdgeAxis.Up:
                axis = _bladeTip.up;
                break;
            case EdgeAxis.Right:
                axis = _bladeTip.right;
                break;
            default:
                axis = _bladeTip.forward;
                break;
        }

        return axis * (_edgeAxisSign < 0 ? -1f : 1f);
    }
}
