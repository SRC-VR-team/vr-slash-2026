using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 【テンプレート】録画モーションで剣モジュールを検証する Play Mode 検証。
/// 複製して改名し、ApplyModule と Expect を対象モジュールに合わせて書き換える。
///
/// やること:
///   録画の区間（TriggerHold → Swing）を1つずつ再生し、標的ごとの命中数を区間ごとに記録する。
///   全区間を2周し、2周の結果が一致する（決定的）こと・シーンのオブジェクト数が増えないことを確かめる。
/// 再生そのものの正しさ（姿勢・入力・頭出し）は SwordMotionFoundationVerification の責務で、ここでは見ない。
/// </summary>
public static class SwordModuleVerificationTemplate
{
    private const int Passes = 2;

    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Evidence = new List<string>();
    private static SwordModuleGameplayTestController _test;
    private static ControllerRecordingPlayer _player;
    private static string _outputDirectory;
    private static float _previousCaptureDeltaTime;
    private static bool _previousRunInBackground;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify Sword Module Template (Play Mode)")]
    public static void Run() => Run(Path.Combine(Path.GetTempPath(), "SwordModuleVerificationTemplate"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open the sword module gameplay test scene and enter Play Mode first.");
        _test = Object.FindAnyObjectByType<SwordModuleGameplayTestController>();
        if (_test == null || _test.Player == null)
            throw new InvalidOperationException("Sword module gameplay test is not loaded.");
        _player = _test.Player;
        _previousCaptureDeltaTime = Time.captureDeltaTime;
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true; // Editor が非フォーカスでも Play を進める
        Time.captureDeltaTime = 1f / Mathf.Max(1, _player.SampleRate);
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(outputDirectory);
        Evidence.Clear();
        Result = "Running";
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
        if (_player != null)
            _player.Release();
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[SwordModuleVerification] " + result);
    }

    private static IEnumerator NextFrame()
    {
        int frame = Time.frameCount;
        while (Time.frameCount == frame)
            yield return null;
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException(label + " | " + _test.Snapshot());
    }

    private static void Record(string line)
    {
        Evidence.Add(line);
        Debug.Log("[SwordModuleVerification] " + line);
    }

    // ───────── モジュールごとに書き換える所 ─────────

    /// <summary>検証対象のモジュールを装着する。例: _test.ApplyUpgrade()（シーンの _upgrade を設定しておく）。</summary>
    private static void ApplyModule()
    {
    }

    /// <summary>
    /// 区間ごとの期待値。hits は標的ごとの命中数。満たさなければ Require で落とす。
    /// 例: ため斬撃なら TriggerHold 区間だけ追加ダメージ、Swing 区間は通常ダメージ、など。
    /// </summary>
    private static void Expect(RecordingSegment segment, int[] hits)
    {
    }

    // ─────────────────────────────────────

    private static IEnumerator PlaySegment(RecordingSegment segment, List<string> table)
    {
        _test.ResetTargets();
        _player.PlaySegment(segment.Kind, segment.Index);
        int frames = 0;
        while (_player.State != ControllerRecordingPlayer.PlaybackState.Holding)
        {
            yield return NextFrame();
            Require(++frames < _player.SampleRate * 20, segment.Label + " timeout");
        }

        int[] hits = _test.HitCounts();
        Expect(segment, hits);
        table.Add($"{segment.Label} hits={string.Join(",", hits)}");
    }

    private static IEnumerator Verify()
    {
        Require(GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage, "InStage");
        Vector3 rigPosition = _player.ReferenceFrame.position;
        ApplyModule();
        yield return NextFrame();

        var segments = _player.TriggerSegments.Concat(_player.SwingSegments).ToList();
        Require(segments.Count > 0, "segments");
        var passes = new List<List<string>>();
        int sceneObjects = -1;
        for (int pass = 0; pass < Passes; pass++)
        {
            var table = new List<string>();
            foreach (RecordingSegment segment in segments)
                yield return PlaySegment(segment, table);

            _player.Release();
            yield return NextFrame();
            int objects = SwordSandboxUtility.CountSceneObjects();
            if (sceneObjects < 0)
                sceneObjects = objects;
            Require(objects == sceneObjects, $"scene objects pass {pass}: {objects} != {sceneObjects}");
            passes.Add(table);
            foreach (string line in table)
                Record($"pass{pass} {line}");
        }

        for (int i = 0; i < segments.Count; i++)
            Require(passes[0][i] == passes[Passes - 1][i], "deterministic " + segments[i].Label);

        int total = passes[0].Sum(line => line.Split('=')[1].Split(',').Sum(int.Parse));
        Require(total > 0, "sword reaches targets at least once");
        Require(Vector3.Distance(rigPosition, _player.ReferenceFrame.position) < 0.001f, "player rig stayed still");
        File.WriteAllLines(Path.Combine(_outputDirectory, "segment-hits.txt"), passes[0]);
        Record("summary " + _test.Snapshot());

        // 見た目の証跡。Editor の update 1回で複数フレーム進むことがあるため、撮影は再生側のフレーム通知で行う。
        int playingFrames = 0;
        string capturePath = Path.Combine(_outputDirectory, "sword-module-template.png");
        void Capture(ControllerRecordingPlayer player)
        {
            if (player.State == ControllerRecordingPlayer.PlaybackState.Playing && ++playingFrames == 40)
                ScreenCapture.CaptureScreenshot(capturePath);
        }

        _player.FrameApplied += Capture;
        try
        {
            _player.PlaySegment(RecordingSegmentKind.TriggerHold, 0);
            while (_player.State != ControllerRecordingPlayer.PlaybackState.Holding)
                yield return NextFrame();
        }
        finally
        {
            _player.FrameApplied -= Capture;
        }

        Require(playingFrames >= 40, "capture frames " + playingFrames);
    }
}
