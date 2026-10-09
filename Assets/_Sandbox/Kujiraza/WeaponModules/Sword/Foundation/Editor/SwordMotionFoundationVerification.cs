using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 接続中 Editor の Play Mode で、録画モーション再生の基盤（ControllerRecordingPlayer）を検証する。
/// 剣モジュールの当たり方はここでは見ない（Sword/Templates 側の責務）。
/// Time.captureDeltaTime を 1/60 に固定し、1フレーム＝録画1サンプルとして比較する。
/// </summary>
public static class SwordMotionFoundationVerification
{
    private const float PositionTolerance = 0.001f;
    private const float AngleTolerance = 0.1f;
    private const int ExpectedSamples = 2728;
    private const int ExpectedRate = 60;
    private const int ExpectedTriggerSegments = 8;

    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Evidence = new List<string>();
    private static SwordMotionFoundationController _test;
    private static ControllerRecordingPlayer _player;
    private static SwordSwingDetector _detector;
    private static string _outputDirectory;
    private static float _previousCaptureDeltaTime;
    private static bool _previousRunInBackground;
    private static Vector3 _originalRigPosition;
    private static Quaternion _originalRigRotation;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify Sword Motion Foundation (Play Mode)")]
    public static void Run() => Run(Path.Combine(Path.GetTempPath(), "SwordMotionFoundationVerification"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open SwordMotionFoundation and enter Play Mode first.");
        _test = Object.FindAnyObjectByType<SwordMotionFoundationController>();
        if (_test == null || _test.Player == null || _test.Sword == null)
            throw new InvalidOperationException("Sword motion foundation is not loaded.");
        _player = _test.Player;
        var sword = new SerializedObject(_test.Sword);
        _detector = (SwordSwingDetector)sword.FindProperty("_swingDetector").objectReferenceValue;
        if (_detector == null)
            throw new InvalidOperationException("SwordWeapon has no SwordSwingDetector.");
        _originalRigPosition = _player.ReferenceFrame.position;
        _originalRigRotation = _player.ReferenceFrame.rotation;
        _previousCaptureDeltaTime = Time.captureDeltaTime;
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true; // Editor が非フォーカスでも Play を進める
        Time.captureDeltaTime = 1f / ExpectedRate;
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(outputDirectory);
        Evidence.Clear();
        Result = "Running";
        _probe = null;
        _player.FrameApplied += OnFrameApplied;
        _detector.OnSwingStarted += OnSwingStarted;
        Steps.Push(Verify());
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Play Mode stopped during verification.");
            if (!Steps.Peek().MoveNext())
            {
                Steps.Pop();
                if (Steps.Count == 0)
                    Finish("PASS");
            }
            else if (Steps.Peek().Current is IEnumerator nested)
            {
                Steps.Push(nested);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Finish("FAIL: " + exception.Message);
        }
    }

    private static void Finish(string result)
    {
        EditorApplication.update -= Tick;
        Steps.Clear();
        Time.captureDeltaTime = _previousCaptureDeltaTime;
        Application.runInBackground = _previousRunInBackground;
        _probe = null;
        if (_detector != null)
            _detector.OnSwingStarted -= OnSwingStarted;
        if (_player != null)
        {
            _player.FrameApplied -= OnFrameApplied;
            _player.Loop = false;
            _player.PlaybackSpeed = 1f;
            _player.Release();
            _player.ReferenceFrame.SetPositionAndRotation(_originalRigPosition, _originalRigRotation);
        }

        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[SwordMotionFoundationVerification] " + result);
    }

    /// <summary>Editor の update は1フレームに複数回来るので、frameCount で次フレームを待つ。</summary>
    private static IEnumerator NextFrame()
    {
        int frame = Time.frameCount;
        while (Time.frameCount == frame)
            yield return null;
    }

    private static IEnumerator Frames(int count)
    {
        for (int i = 0; i < count; i++)
            yield return NextFrame();
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException(label + " | " + _test.Snapshot());
    }

    private static void Record(string label)
    {
        string line = label + " " + _test.Snapshot();
        Evidence.Add(line);
        Debug.Log("[SwordMotionFoundationVerification] " + line);
    }

    private static int UpdatedAnchorsSubscribers()
    {
        FieldInfo field = typeof(OVRCameraRig).GetField(
            "UpdatedAnchors",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
        );
        return (field?.GetValue(_player.Rig) as Delegate)?.GetInvocationList().Length ?? 0;
    }

    private static bool ReadInput(string property) =>
        (bool)typeof(PlayerInput).GetProperty(property).GetValue(_player.PlayerInput);

    // ───────── フレームごとの観測 ─────────
    // Editor の update 1回で Play が複数フレーム進むことがあるため、フレーム単位の検査は
    // ControllerRecordingPlayer.FrameApplied（LateUpdate で姿勢確定直後、SwordWeapon が刃を読む前）で行う。

    private sealed class Probe
    {
        public string Label;
        public bool CheckInput;
        public string Failure;
        public int FirstIndex = -1;
        public int LastIndex = -1;
        public int PlayingFrames;
        public int ApproachFrames;
        public int ApproachSwingStarts;
        public int Rises;
        public bool PreviousHeld;
        public float PreviousTime;
        public int CaptureAtFrame = -1;
        public string CapturePath;
    }

    private static Probe _probe;

    private static Probe StartProbe(string label)
    {
        _probe = new Probe
        {
            Label = label,
            CheckInput = _player.IsInputAvailable("RightTriggerHeld"),
        };
        return _probe;
    }

    private static void OnFrameApplied(ControllerRecordingPlayer player)
    {
        Probe probe = _probe;
        if (probe == null || probe.Failure != null)
            return;

        try
        {
            ObserveFrame(probe, player);
        }
        catch (Exception exception)
        {
            probe.Failure = exception.Message;
        }
    }

    private static void ObserveFrame(Probe probe, ControllerRecordingPlayer player)
    {
        switch (player.State)
        {
            case ControllerRecordingPlayer.PlaybackState.Approaching:
                // 寄せで振り判定が出ないことは OnSwingStarted で見る。
                probe.ApproachFrames++;
                if (probe.CheckInput)
                    Require(!ReadInput("RightTriggerHeld"), $"{probe.Label} trigger off while approaching");
                break;

            case ControllerRecordingPlayer.PlaybackState.Playing:
                int index = player.CurrentSampleIndex;
                if (probe.FirstIndex < 0)
                {
                    probe.FirstIndex = index;
                }
                else
                {
                    float step = player.CurrentTime - probe.PreviousTime;
                    Require(
                        Mathf.Abs(step - Time.deltaTime * player.PlaybackSpeed) < 1e-4f,
                        $"{probe.Label} time step {step:F5} at sample={index}"
                    );
                    Require(index - probe.LastIndex is 0 or 1, $"{probe.Label} sample step {probe.LastIndex}->{index}");
                }

                probe.PreviousTime = player.CurrentTime;
                probe.LastIndex = index;
                probe.PlayingFrames++;
                RequirePoseMatches(player.CurrentTime, probe.Label);
                if (probe.PlayingFrames == probe.CaptureAtFrame)
                    ScreenCapture.CaptureScreenshot(probe.CapturePath);
                if (probe.CheckInput)
                {
                    Require(!player.PlayerInput.enabled, "PlayerInput disabled while injecting");
                    bool held = ReadInput("RightTriggerHeld");
                    Require(held == player.Recording.samples[index].rightTriggerHeld, $"{probe.Label} RightTriggerHeld sample={index}");
                    Require(ReadInput("RightTriggerPressed") == (held && !probe.PreviousHeld), $"{probe.Label} RightTriggerPressed sample={index}");
                    if (held && !probe.PreviousHeld)
                        probe.Rises++;
                    probe.PreviousHeld = held;
                }

                break;

            case ControllerRecordingPlayer.PlaybackState.Holding:
                probe.LastIndex = player.CurrentSampleIndex;
                if (probe.CheckInput)
                    Require(!ReadInput("RightTriggerHeld"), $"{probe.Label} trigger off while holding");
                break;
        }
    }

    // 振り判定は SwordSwingDetector の結果をそのまま使う（判定式を複製しない）。
    private static void OnSwingStarted(SwordSwing swing)
    {
        if (_probe != null && _player.State == ControllerRecordingPlayer.PlaybackState.Approaching)
            _probe.ApproachSwingStarts++;
    }

    private static void RequireProbe(Probe probe)
    {
        Require(probe.Failure == null, probe.Failure ?? string.Empty);
        Require(
            probe.ApproachSwingStarts == 0,
            $"{probe.Label} swing started {probe.ApproachSwingStarts} time(s) while approaching"
        );
    }

    private static IEnumerator WaitForState(ControllerRecordingPlayer.PlaybackState state, string label, float seconds = 20f)
    {
        int frames = 0;
        while (_player.State != state)
        {
            yield return NextFrame();
            Require(++frames < ExpectedRate * seconds, $"{label} timeout waiting {state}");
        }
    }

    /// <summary>
    /// アンカーが「基準 Transform × 録画（再生時刻で隣接サンプルを補間）」と一致しているか。
    /// 再生時刻はサンプル境界に揃うとは限らない（寄せ終わりの端数を持ち越す）ため、補間で比べる。
    /// </summary>
    private static void RequirePoseMatches(float seconds, string label)
    {
        List<ControllerFrameSample> samples = _player.Recording.samples;
        float f = Mathf.Clamp(seconds * ExpectedRate, 0f, samples.Count - 1);
        int i = Mathf.Min(Mathf.FloorToInt(f), samples.Count - 1);
        int j = Mathf.Min(i + 1, samples.Count - 1);
        Vector3 localPosition = Vector3.Lerp(samples[i].rightPosition, samples[j].rightPosition, f - i);
        Quaternion localRotation = Quaternion.Slerp(samples[i].rightRotation, samples[j].rightRotation, f - i);
        Transform frame = _player.ReferenceFrame;
        Vector3 expectedPosition = frame.position + frame.rotation * localPosition;
        Quaternion expectedRotation = frame.rotation * localRotation;
        float positionError = Vector3.Distance(_player.HandAnchor.position, expectedPosition);
        float angleError = Quaternion.Angle(_player.HandAnchor.rotation, expectedRotation);
        Require(
            positionError < PositionTolerance && angleError < AngleTolerance,
            $"{label} pose t={seconds:F4} sample={f:F3} posErr={positionError:F5} angErr={angleError:F3}"
        );
    }

    private static IEnumerator Verify()
    {
        // 1. 録画と区間
        ControllerRecording recording = _player.Recording;
        Require(recording != null, "recording loaded");
        Require(recording.samples.Count == ExpectedSamples, "sample count " + recording.samples.Count);
        Require(recording.sampleRateHz == ExpectedRate, "sample rate " + recording.sampleRateHz);
        Require(_player.TriggerSegments.Count == ExpectedTriggerSegments, "trigger segments " + _player.TriggerSegments.Count);
        Require(_player.SwingSegments.Count > 0, "swing segments");
        Evidence.Add("triggers " + string.Join(", ", _player.TriggerSegments));
        Evidence.Add("swings " + string.Join(", ", _player.SwingSegments));
        Require(GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage, "InStage");

        int subscribers = UpdatedAnchorsSubscribers();
        int sceneObjects = SwordSandboxUtility.CountSceneObjects();
        bool rightTrigger = _player.IsInputAvailable("RightTriggerHeld");
        int roll = Mathf.RoundToInt(0.4f * ExpectedRate);

        // 2. 区間の頭出し: 低速で寄せ → 1フレーム1サンプル → 区間終端で停止。
        //    2つ目は1つ目の終端（Holding）からの頭出しになる。
        for (int i = 0; i < 2; i++)
        {
            RecordingSegment segment = _player.TriggerSegments[i];
            int expectedStart = segment.StartSample - roll;
            int expectedEnd = Mathf.Min(segment.EndSample + roll, recording.samples.Count - 1);
            int finished = _player.FinishedCount;
            Probe probe = StartProbe(segment.Label);
            _player.PlaySegment(RecordingSegmentKind.TriggerHold, i);
            yield return WaitForState(ControllerRecordingPlayer.PlaybackState.Holding, segment.Label);
            Vector3 holdPose = _player.HandAnchor.position;
            yield return Frames(10);
            RequireProbe(probe);
            Require(probe.ApproachFrames > 0, segment.Label + " approached");
            Require(Mathf.Abs(probe.FirstIndex - expectedStart) <= 1, $"{segment.Label} start {probe.FirstIndex} != {expectedStart}");
            Require(Mathf.Abs(probe.LastIndex - expectedEnd) <= 1, $"{segment.Label} end {probe.LastIndex} != {expectedEnd}");
            Require(probe.PlayingFrames >= expectedEnd - expectedStart - 1, $"{segment.Label} playing frames {probe.PlayingFrames}");
            Require(_player.FinishedCount == finished + 1, segment.Label + " finished once");
            Require(Vector3.Distance(holdPose, _player.HandAnchor.position) < PositionTolerance, segment.Label + " hold pose");
            if (rightTrigger)
                Require(probe.Rises >= 1, segment.Label + " trigger rise");
            Record(
                $"{segment.Label} samples={probe.FirstIndex}..{probe.LastIndex} frames={probe.PlayingFrames} "
                    + $"approach={probe.ApproachFrames}f approachSwings={probe.ApproachSwingStarts} rises={probe.Rises}"
            );
        }

        Evidence.Add(rightTrigger
            ? "right trigger injection: checked"
            : "right trigger injection: unavailable (pre-#204) - skipped");

        // 3. 基準 Transform（PlayerRig ルート）を動かしても剣が付いてくる
        _player.Release();
        yield return NextFrame();
        _player.ReferenceFrame.SetPositionAndRotation(
            _originalRigPosition + new Vector3(3f, 0.5f, -2f),
            _originalRigRotation * Quaternion.Euler(0f, 90f, 0f)
        );
        yield return NextFrame();
        Probe moved = StartProbe("moved rig");
        _player.PlaySegment(RecordingSegmentKind.Swing, 0);
        yield return WaitForState(ControllerRecordingPlayer.PlaybackState.Holding, moved.Label);
        RequireProbe(moved);
        Require(moved.PlayingFrames > 10, "moved rig frames " + moved.PlayingFrames);
        _probe = null;
        _player.Release();
        yield return NextFrame();
        _player.ReferenceFrame.SetPositionAndRotation(_originalRigPosition, _originalRigRotation);
        Record($"moved rig follow frames={moved.PlayingFrames} approach={moved.ApproachFrames}f approachSwings={moved.ApproachSwingStarts}");

        // 4. 再生 / 解除 / 無効化・再有効化 / ループ を繰り返しても増殖しない
        _player.PlaybackSpeed = 4f;
        for (int repeat = 0; repeat < 3; repeat++)
        {
            _player.PlaySegment(RecordingSegmentKind.Swing, repeat);
            yield return Frames(15);
            _player.enabled = false;
            yield return NextFrame();
            Require(_player.State == ControllerRecordingPlayer.PlaybackState.Released, "disable releases");
            Require(_player.PlayerInput.enabled, "disable restores PlayerInput");
            _player.enabled = true;
            _player.Loop = true;
            int finished = _player.FinishedCount;
            _player.PlaySegment(RecordingSegmentKind.Swing, repeat);
            for (int i = 0; i < ExpectedRate * 20 && _player.FinishedCount < finished + 2; i++)
                yield return NextFrame();
            Require(_player.FinishedCount >= finished + 2, "loop repeats");
            _player.Loop = false;
            _player.Release();
            yield return NextFrame();
        }

        _player.PlaybackSpeed = 1f;
        Require(UpdatedAnchorsSubscribers() == subscribers, $"UpdatedAnchors subscribers {UpdatedAnchorsSubscribers()} != {subscribers}");
        Require(SwordSandboxUtility.CountSceneObjects() == sceneObjects, "scene object count");
        Require(_player.PlayerInput.enabled, "PlayerInput restored");
        Record("repeat / disable / loop");

        // 5. 見た目の証跡（区間再生の途中、トリガー区間の頭付近）
        Probe capture = StartProbe("capture");
        capture.CaptureAtFrame = roll + 10;
        capture.CapturePath = Path.Combine(_outputDirectory, "sword-motion-foundation.png");
        _player.PlaySegment(RecordingSegmentKind.TriggerHold, 0);
        yield return WaitForState(ControllerRecordingPlayer.PlaybackState.Holding, capture.Label);
        RequireProbe(capture);
        _probe = null;
        _player.Release();
        yield return NextFrame();
    }
}
