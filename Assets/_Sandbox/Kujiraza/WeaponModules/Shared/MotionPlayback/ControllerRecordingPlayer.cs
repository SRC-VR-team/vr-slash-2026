using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// 【Sandbox 専用・製品には載せない】<see cref="ControllerMotionRecorder"/> の録画（#205）を再生し、
/// 右手アンカーと PlayerInput を録画どおりに動かす。本番コード（PlayerRig・武器・入力）は変更しない。
///
/// 姿勢:
///   録画は「PlayerRig が原点・無回転」のシーンで取ったワールド座標なので、PlayerRig ルート基準の
///   相対姿勢として扱う。船（ShipMover）が PlayerRig ごと動いても剣は取り残されない。
///   OVRCameraRig がアンカーを更新した直後（UpdatedAnchors）と LateUpdate の先頭で上書きする。
///   実行順 -200 なので、既定順の SwordWeapon.LateUpdate より先に姿勢が決まる。
///
/// 頭出し:
///   別の姿勢へ瞬間移動すると、剣の判定は1フレームで大きく振ったとみなして誤ヒットする。
///   そのため再生開始時は、開始姿勢まで低速（_approachSpeed）で寄せてから再生する（Approaching）。
///   再生が終わると最後の姿勢のまま止まる（Holding）。トラッキングに戻すのは <see cref="Release"/> だけで、
///   戻した瞬間はアンカーが飛ぶ可能性がある（検証の途中で呼ばない）。
///
/// 入力:
///   PlayerInput は Update で毎フレーム実機入力を書くため、後から上書きしても実行順次第で負ける。
///   再生中は PlayerInput を無効化し、このコンポーネントが代わりに PlayerInput.Update を呼んで
///   実機/マウス入力を通したあと、流し込む項目だけをプロパティ名で上書きする。
///   プロパティが無い（例: #204 未マージで RightTriggerHeld が無い）場合は警告して、その項目だけ飛ばす。
///   Release / 無効化で PlayerInput の有効状態を元に戻す。
/// </summary>
[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public sealed class ControllerRecordingPlayer : MonoBehaviour
{
    public enum PlaybackState
    {
        /// <summary>何もしていない。アンカーはトラッキング任せ、PlayerInput は通常どおり。</summary>
        Released,

        /// <summary>開始姿勢へ低速で寄せている。</summary>
        Approaching,

        /// <summary>録画を再生している。</summary>
        Playing,

        /// <summary>再生を終え、最後の姿勢で止まっている。</summary>
        Holding,
    }

    [Header("録画")]
    [SerializeField]
    private TextAsset _recordingJson;

    [Header("対象（未指定なら実行時に探す）")]
    [SerializeField]
    private OVRCameraRig _rig;

    [Tooltip("録画座標の基準。未指定なら OVRCameraRig の最上位（PlayerRig ルート）。")]
    [SerializeField]
    private Transform _referenceFrame;

    [SerializeField]
    private PlayerInput _playerInput;

    [Header("再生")]
    [SerializeField, Min(0.05f)]
    private float _playbackSpeed = 1f;

    [SerializeField]
    private bool _loop;

    [Tooltip("区間の開始より前から再生する秒数（振りかぶりを含める）。")]
    [SerializeField, Min(0f)]
    private float _preRollSeconds = 0.4f;

    [Tooltip("区間の終了より後まで再生する秒数（振り抜きを含める）。")]
    [SerializeField, Min(0f)]
    private float _postRollSeconds = 0.4f;

    [Tooltip("開始姿勢へ寄せる速さ (m/s)。剣の振り判定に掛からない遅さにする。")]
    [SerializeField, Min(0.05f)]
    private float _approachSpeed = 0.6f;

    [Tooltip("手から刃先までのおおよその長さ (m)。回転による刃先の移動量を見積もる。")]
    [SerializeField, Min(0f)]
    private float _approachLeverLength = 0.9f;

    [Header("区間の自動抽出")]
    [Tooltip("Swing 区間とみなす手の速さ (m/s)。")]
    [SerializeField, Min(0.1f)]
    private float _swingSpeedThreshold = 1.5f;

    [Header("PlayerInput への流し込み")]
    [Tooltip("RightTriggerHeld / RightTriggerPressed（#204）。")]
    [SerializeField]
    private bool _injectRightTrigger = true;

    [Tooltip("FireHeld / FirePressed（左トリガー＝銃）。剣の検証では通常オフ。")]
    [SerializeField]
    private bool _injectLeftTrigger;

    [Tooltip("GripHeld（左グリップ）。")]
    [SerializeField]
    private bool _injectLeftGrip;

    [Tooltip("ChargeHeld（#167）。")]
    [SerializeField]
    private bool _injectCharge;

    private bool _holdChargeForSandbox;

    private sealed class InputChannel
    {
        public string HeldName;
        public string PressedName;
        public Func<ControllerFrameSample, bool> Read;
        public Func<ControllerRecordingPlayer, bool> Enabled;
        public PropertyInfo Held;
        public PropertyInfo Pressed;
        public bool Resolved;
        public bool Previous;
        public bool Value;
    }

    private static readonly MethodInfo PlayerInputUpdate = typeof(PlayerInput).GetMethod(
        "Update",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
    );

    private readonly InputChannel[] _channels =
    {
        new InputChannel
        {
            HeldName = "RightTriggerHeld",
            PressedName = "RightTriggerPressed",
            Read = s => s.rightTriggerHeld,
            Enabled = p => p._injectRightTrigger,
        },
        new InputChannel
        {
            HeldName = "FireHeld",
            PressedName = "FirePressed",
            Read = s => s.fireHeld,
            Enabled = p => p._injectLeftTrigger,
        },
        new InputChannel
        {
            HeldName = "GripHeld",
            Read = s => s.gripHeld,
            Enabled = p => p._injectLeftGrip,
        },
        new InputChannel
        {
            HeldName = "ChargeHeld",
            Read = s => s.rightTriggerHeld,
            Enabled = p => p._injectCharge,
        },
    };

    private ControllerRecording _recording;
    private List<RecordingSegment> _triggerSegments;
    private List<RecordingSegment> _swingSegments;
    private OVRCameraRig _subscribedRig;

    private PlaybackState _state = PlaybackState.Released;
    private float _rangeStart;
    private float _rangeEnd;
    private float _time;
    private string _label = "none";

    private Vector3 _approachFromPosition;
    private Quaternion _approachFromRotation;
    private float _approachDuration;
    private float _approachElapsed;

    private Vector3 _localPosition;
    private Quaternion _localRotation = Quaternion.identity;
    private bool _disabledPlayerInput;

    public PlaybackState State => _state;
    public bool Paused { get; set; }
    public bool Loop
    {
        get => _loop;
        set => _loop = value;
    }
    public float PlaybackSpeed
    {
        get => _playbackSpeed;
        set => _playbackSpeed = Mathf.Max(0.05f, value);
    }

    /// <summary>再生中の位置（録画先頭からの秒）。</summary>
    public float CurrentTime => _time;
    public float RangeStart => _rangeStart;
    public float RangeEnd => _rangeEnd;
    public string CurrentLabel => _label;

    /// <summary>いま姿勢と入力の元にしているサンプル番号。</summary>
    public int CurrentSampleIndex => Recording == null ? -1 : SampleIndexAt(_time);

    /// <summary>区間の再生を最後まで終えた回数（ループ1周ごとにも増える）。</summary>
    public int FinishedCount { get; private set; }

    /// <summary>再生（PlayRange）を始めた回数。</summary>
    public int StartedCount { get; private set; }

    public event Action<ControllerRecordingPlayer> PlaybackFinished;

    /// <summary>
    /// 再生中の毎フレーム、LateUpdate で姿勢を確定した直後に呼ばれる（SwordWeapon が刃を読む前）。
    /// 検証はここで「そのフレームに武器が見る姿勢・入力」を確かめる。
    /// </summary>
    public event Action<ControllerRecordingPlayer> FrameApplied;

    public OVRCameraRig Rig => _rig;
    public Transform ReferenceFrame => _referenceFrame;
    public Transform HandAnchor => _rig != null ? _rig.rightHandAnchor : null;
    public PlayerInput PlayerInput => _playerInput;

    /// <summary>再生側が意図している右手のローカル姿勢（ReferenceFrame 基準）。</summary>
    public Pose CurrentLocalPose => new Pose(_localPosition, _localRotation);

    public ControllerRecording Recording
    {
        get
        {
            if (_recording == null && _recordingJson != null)
            {
                _recording = JsonUtility.FromJson<ControllerRecording>(_recordingJson.text);
                if (_recording == null || _recording.samples.Count == 0)
                {
                    Debug.LogError("[RecordingPlayer] 録画を読み込めませんでした。", this);
                    _recording = null;
                }
            }

            return _recording;
        }
    }

    public int SampleRate => Recording != null ? Mathf.Max(1, Recording.sampleRateHz) : 60;
    public float Duration =>
        Recording != null ? (Recording.samples.Count - 1) / (float)SampleRate : 0f;

    public IReadOnlyList<RecordingSegment> TriggerSegments =>
        _triggerSegments ??= Recording != null
            ? ControllerRecordingSegments.TriggerHolds(Recording)
            : new List<RecordingSegment>();

    public IReadOnlyList<RecordingSegment> SwingSegments =>
        _swingSegments ??= Recording != null
            ? ControllerRecordingSegments.Swings(Recording, _swingSpeedThreshold)
            : new List<RecordingSegment>();

    public IReadOnlyList<RecordingSegment> Segments(RecordingSegmentKind kind) =>
        kind == RecordingSegmentKind.TriggerHold ? TriggerSegments : SwingSegments;

    /// <summary>流し込み先のプロパティが PlayerInput にあるか（例: #204 前は RightTriggerHeld が無い）。</summary>
    public bool IsInputAvailable(string heldPropertyName)
    {
        foreach (InputChannel channel in _channels)
        {
            if (channel.HeldName == heldPropertyName)
            {
                ResolveChannel(channel);
                return channel.Held != null;
            }
        }

        return false;
    }

    /// <summary>このフレームに流し込んだ値（流し込んでいなければ false）。</summary>
    public bool InjectedValue(string heldPropertyName)
    {
        foreach (InputChannel channel in _channels)
        {
            if (channel.HeldName == heldPropertyName)
                return channel.Value;
        }

        return false;
    }

    public ControllerFrameSample CurrentSample =>
        Recording != null ? Recording.samples[Mathf.Max(0, CurrentSampleIndex)] : default;

    // ───────── 操作 ─────────

    public void PlayAll() => PlayRange(0f, Duration, "All");

    public void PlaySegment(RecordingSegmentKind kind, int index)
    {
        IReadOnlyList<RecordingSegment> list = Segments(kind);
        if (index < 0 || index >= list.Count)
        {
            Debug.LogWarning($"[RecordingPlayer] {kind} の区間 {index + 1} はありません（全{list.Count}）。", this);
            return;
        }

        RecordingSegment segment = list[index];
        PlayRange(
            segment.StartSample / (float)SampleRate - _preRollSeconds,
            segment.EndSample / (float)SampleRate + _postRollSeconds,
            segment.Label
        );
    }

    /// <summary>直前と同じ範囲を最初から再生する。</summary>
    public void Replay()
    {
        if (_label == "none")
            PlayAll();
        else
            PlayRange(_rangeStart, _rangeEnd, _label);
    }

    public void PlayRange(float startSeconds, float endSeconds, string label)
    {
        if (!EnsureReady())
            return;

        _rangeStart = Mathf.Clamp(startSeconds, 0f, Duration);
        _rangeEnd = Mathf.Clamp(endSeconds, _rangeStart, Duration);
        _label = label;
        _time = _rangeStart;
        Paused = false;
        StartedCount++;
        BeginApproach();
    }

    /// <summary>再生をやめ、アンカーをトラッキングへ、PlayerInput を通常動作へ戻す。</summary>
    public void Release()
    {
        _state = PlaybackState.Released;
        Paused = false;
        _holdChargeForSandbox = false;
        foreach (InputChannel channel in _channels)
        {
            channel.Previous = false;
            channel.Value = false;
        }

        RestorePlayerInput();
    }

    public void SetChargeHeldForSandbox(bool held)
    {
        _holdChargeForSandbox = held;
    }

    public string Snapshot()
    {
        string rightTrigger = IsInputAvailable("RightTriggerHeld")
            ? InjectedValue("RightTriggerHeld").ToString()
            : "unavailable";
        return $"playback={_state}{(Paused ? "(paused)" : string.Empty)} label={_label} "
            + $"t={_time:F3}/{_rangeEnd:F3} sample={CurrentSampleIndex} speed={_playbackSpeed:0.##} "
            + $"loop={_loop} started={StartedCount} finished={FinishedCount} rightTrigger={rightTrigger}";
    }

    // ───────── Unity ─────────

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        Unsubscribe();
        Release();
    }

    private void Update()
    {
        if (_state == PlaybackState.Released || !EnsureReady())
            return;

        float dt = Paused ? 0f : Time.deltaTime;
        switch (_state)
        {
            case PlaybackState.Approaching:
                _approachElapsed += dt;
                float t = _approachDuration <= 0f ? 1f : Mathf.Clamp01(_approachElapsed / _approachDuration);
                SamplePose(_rangeStart, out Vector3 targetPosition, out Quaternion targetRotation);
                _localPosition = Vector3.Lerp(_approachFromPosition, targetPosition, t);
                _localRotation = Quaternion.Slerp(_approachFromRotation, targetRotation, t);
                if (t >= 1f)
                    _state = PlaybackState.Playing;
                break;

            case PlaybackState.Playing:
                _time += dt * _playbackSpeed;
                if (_time >= _rangeEnd)
                {
                    _time = _rangeEnd;
                    SamplePose(_time, out _localPosition, out _localRotation);
                    FinishedCount++;
                    if (_loop)
                    {
                        _time = _rangeStart;
                        BeginApproach();
                    }
                    else
                    {
                        _state = PlaybackState.Holding;
                    }

                    PlaybackFinished?.Invoke(this);
                }
                else
                {
                    SamplePose(_time, out _localPosition, out _localRotation);
                }

                break;
        }

        ApplyPose();
        UpdateInput();
    }

    private void LateUpdate()
    {
        // UpdatedAnchors が来ない環境（実機なしの Editor）でも、SwordWeapon が読む前に姿勢を保証する。
        if (_state == PlaybackState.Released)
            return;

        ApplyPose();
        FrameApplied?.Invoke(this);
    }

    private void HandleUpdatedAnchors(OVRCameraRig rig)
    {
        if (_state != PlaybackState.Released)
            ApplyPose();
    }

    // ───────── 内部 ─────────

    private bool EnsureReady()
    {
        ResolveReferences();
        return Recording != null && HandAnchor != null && _referenceFrame != null;
    }

    private void ResolveReferences()
    {
        if (_rig == null)
            _rig = FindAnyObjectByType<OVRCameraRig>();
        if (_referenceFrame == null && _rig != null)
            _referenceFrame = _rig.transform.root;
        if (_playerInput == null)
            _playerInput = FindAnyObjectByType<PlayerInput>();

        if (_rig != _subscribedRig && isActiveAndEnabled)
        {
            Unsubscribe();
            if (_rig != null)
            {
                _rig.UpdatedAnchors += HandleUpdatedAnchors;
                _subscribedRig = _rig;
            }
        }
    }

    private void Unsubscribe()
    {
        if (_subscribedRig != null)
            _subscribedRig.UpdatedAnchors -= HandleUpdatedAnchors;
        _subscribedRig = null;
    }

    private void BeginApproach()
    {
        Transform anchor = HandAnchor;
        Quaternion inverse = Quaternion.Inverse(_referenceFrame.rotation);
        _approachFromPosition =
            _state == PlaybackState.Released
                ? inverse * (anchor.position - _referenceFrame.position)
                : _localPosition;
        _approachFromRotation =
            _state == PlaybackState.Released ? inverse * anchor.rotation : _localRotation;

        SamplePose(_rangeStart, out Vector3 targetPosition, out Quaternion targetRotation);
        float travel =
            Vector3.Distance(_approachFromPosition, targetPosition)
            + Quaternion.Angle(_approachFromRotation, targetRotation) * Mathf.Deg2Rad * _approachLeverLength;
        _approachDuration = Mathf.Min(travel / _approachSpeed, 5f);
        _approachElapsed = 0f;
        _localPosition = _approachFromPosition;
        _localRotation = _approachFromRotation;
        _state = PlaybackState.Approaching;
    }

    private int SampleIndexAt(float seconds) =>
        Mathf.Clamp(Mathf.FloorToInt(seconds * SampleRate + 1e-3f), 0, Recording.samples.Count - 1);

    private void SamplePose(float seconds, out Vector3 position, out Quaternion rotation)
    {
        List<ControllerFrameSample> samples = Recording.samples;
        float f = Mathf.Clamp(seconds * SampleRate, 0f, samples.Count - 1);
        int i = Mathf.Min(Mathf.FloorToInt(f), samples.Count - 1);
        int j = Mathf.Min(i + 1, samples.Count - 1);
        float t = f - i;
        position = Vector3.Lerp(samples[i].rightPosition, samples[j].rightPosition, t);
        rotation = Quaternion.Slerp(samples[i].rightRotation, samples[j].rightRotation, t);
    }

    private void ApplyPose()
    {
        Transform anchor = HandAnchor;
        if (anchor == null || _referenceFrame == null)
            return;

        anchor.SetPositionAndRotation(
            _referenceFrame.position + _referenceFrame.rotation * _localPosition,
            _referenceFrame.rotation * _localRotation
        );
    }

    private void UpdateInput()
    {
        if (_playerInput == null)
            return;

        bool anyEnabled = false;
        foreach (InputChannel channel in _channels)
            anyEnabled |= channel.Enabled(this) && ResolveChannel(channel);
        if (!anyEnabled)
        {
            RestorePlayerInput();
            return;
        }

        if (_playerInput.enabled)
        {
            _playerInput.enabled = false;
            _disabledPlayerInput = true;
        }

        // 流し込まない項目は、実機/マウスの入力をそのまま通す。
        PlayerInputUpdate?.Invoke(_playerInput, null);

        ControllerFrameSample sample = CurrentSample;
        bool playing = _state == PlaybackState.Playing;
        foreach (InputChannel channel in _channels)
        {
            if (!channel.Enabled(this) || channel.Held == null)
                continue;

            bool held = playing && channel.Read(sample);
            if (channel.HeldName == "ChargeHeld" && _injectCharge && _state != PlaybackState.Released)
                held |= _holdChargeForSandbox;
            channel.Held.SetValue(_playerInput, held);
            channel.Pressed?.SetValue(_playerInput, held && !channel.Previous);
            channel.Previous = held;
            channel.Value = held;
        }
    }

    private bool ResolveChannel(InputChannel channel)
    {
        if (channel.Resolved)
            return channel.Held != null;

        channel.Resolved = true;
        channel.Held = FindWritable(channel.HeldName);
        channel.Pressed = channel.PressedName != null ? FindWritable(channel.PressedName) : null;
        if (channel.Held == null)
        {
            Debug.LogWarning(
                $"[RecordingPlayer] PlayerInput.{channel.HeldName} が無いため、この入力は流し込みません。",
                this
            );
        }

        return channel.Held != null;
    }

    private static PropertyInfo FindWritable(string name)
    {
        PropertyInfo property = typeof(PlayerInput).GetProperty(
            name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
        );
        return property != null && property.PropertyType == typeof(bool) && property.GetSetMethod(true) != null
            ? property
            : null;
    }

    private void RestorePlayerInput()
    {
        if (_disabledPlayerInput && _playerInput != null)
            _playerInput.enabled = true;
        _disabledPlayerInput = false;
    }
}
