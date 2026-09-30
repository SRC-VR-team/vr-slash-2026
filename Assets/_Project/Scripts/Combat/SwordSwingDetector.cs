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
/// 射影に使う軸は刃モデルの向きに依存するので、計測してから決める（_swingAxis）。
/// 速度も軸も同じ座標系へ移してから内積を取るので、基準が動いても・回っても比が崩れない。
/// </summary>
[DisallowMultipleComponent]
public sealed class SwordSwingDetector : MonoBehaviour
{
    /// <summary>射影に使う剣のローカル軸。</summary>
    public enum SwingAxis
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

    [Header("振りの軸（#150 フェーズ1の計測結果で決める）")]
    [Tooltip("刃先の速度をこの軸へ射影して「振り」らしさを測る。向きは両方向とも振りとして扱う")]
    [SerializeField]
    private SwingAxis _swingAxis = SwingAxis.Forward;

    [Header("しきい値（m/s）")]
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
        Vector3 localAxis = reference != null
            ? reference.InverseTransformVector(AxisDirection())
            : AxisDirection();
        // 振りは両方向とも拾う（#150 レビュー指摘 B2）。
        float projectedSpeed = Mathf.Abs(Vector3.Dot(localVelocity, localAxis));
        // エフェクトはワールドの向きを使うので、相対速度をワールドの向きへ戻しておく。
        Vector3 relativeWorldVelocity = reference != null
            ? reference.TransformVector(localVelocity)
            : localVelocity;

        bool startedThisFrame = false;
        if (!IsSwinging)
        {
            bool fastEnough =
                projectedSpeed > _startSpeedThreshold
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

        Vector3 sweepStart = startedThisFrame && _hasStartCandidate
            ? _startCandidateTipPosition
            : previousWorldTipPosition;
        if (startedThisFrame)
            _hasStartCandidate = false;

        var swing = new SwordSwing(
            _bladeRoot.position,
            tipPosition,
            sweepStart,
            relativeWorldVelocity);

        if (startedThisFrame)
        {
            OnSwingStarted?.Invoke(swing);
        }

        // 開始したフレームも掃引する。しきい値を超えていた間の移動をまとめて掃引するため。
        OnSwingTick?.Invoke(swing);

        // 開始したフレームでは終了を見ない。同じフレームで開いて閉じるのを避ける。
        if (startedThisFrame)
            return;

        if (projectedSpeed < _endSpeedThreshold)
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

    private Vector3 AxisDirection()
    {
        switch (_swingAxis)
        {
            case SwingAxis.Up:
                return _bladeTip.up;
            case SwingAxis.Right:
                return _bladeTip.right;
            default:
                return _bladeTip.forward;
        }
    }
}
