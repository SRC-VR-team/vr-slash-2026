using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>#150 剣斬撃エフェクトを録画区間ごとに再生し、命中位置・向き・刃筋を検証する。</summary>
public static class SwordSlashEffectVerification
{
    private const float PlaneAngleWarning = 30f;
    private const float SurfaceDistanceWarning = 0.05f;
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Evidence = new List<string>();
    private static readonly List<BladeSample> BladeSamples = new List<BladeSample>();
    private static readonly List<HitRecord> SegmentHits = new List<HitRecord>();
    private static readonly List<EffectRecord> SegmentEffects = new List<EffectRecord>();
    private static readonly Dictionary<string, List<CaptureCandidate>> BaselineCandidates =
        new Dictionary<string, List<CaptureCandidate>>();
    private static readonly Dictionary<string, List<FilteredHit>> BaselineHits =
        new Dictionary<string, List<FilteredHit>>();
    private static readonly List<CaptureRequest> Captures = new List<CaptureRequest>();
    private static SwordSlashEffectGameplayTestController _test;
    private static ControllerRecordingPlayer _player;
    private static SwordSwingDetector _detector;
    private static LineRenderer _trail;
    private static Camera _captureCamera;
    private static readonly List<Camera> DisabledCameras = new List<Camera>();
    private static readonly List<CaptureCandidate> CaptureCandidates = new List<CaptureCandidate>();
    private static CaptureCandidate _activeCaptureCandidate;
    private static bool _captureReplay;
    private static string _outputDirectory;
    private static string _currentSegmentLabel;
    private static int _currentPass;
    private static int _captureCount;
    private static float _previousCaptureDeltaTime;
    private static bool _previousRunInBackground;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify Sword Slash Effect (Play Mode)")]
    public static void RunFromMenu() => Run(Path.Combine(Path.GetTempPath(), "SwordSlashEffectVerification"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open SwordSlashEffectGameplayTest and enter Play Mode first.");

        _test = Object.FindAnyObjectByType<SwordSlashEffectGameplayTestController>();
        _detector = Object.FindAnyObjectByType<SwordSwingDetector>();
        if (_test == null || _test.Player == null || _test.Sword == null || _test.EffectPlayer == null || _detector == null)
            throw new InvalidOperationException("Sword slash effect test references are incomplete.");

        _player = _test.Player;
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(outputDirectory);
        foreach (string png in Directory.GetFiles(outputDirectory, "*.png"))
            File.Delete(png);
        Evidence.Clear();
        BladeSamples.Clear();
        SegmentHits.Clear();
        SegmentEffects.Clear();
        BaselineHits.Clear();
        BaselineCandidates.Clear();
        CaptureCandidates.Clear();
        _captureReplay = false;
        Captures.Clear();
        _captureCount = 0;
        _previousCaptureDeltaTime = Time.captureDeltaTime;
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        Time.captureDeltaTime = 1f / Mathf.Max(1, _player.SampleRate);
        CreateTrailRenderer();
        _test.Sword.OnHitLanded += HandleHitLanded;
        _test.EffectPlayer.EffectPlayed += HandleEffectPlayed;
        _player.FrameApplied += HandleFrameApplied;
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
        if (_test != null && _test.Sword != null)
            _test.Sword.OnHitLanded -= HandleHitLanded;
        if (_test != null && _test.EffectPlayer != null)
            _test.EffectPlayer.EffectPlayed -= HandleEffectPlayed;
        if (_player != null)
            _player.FrameApplied -= HandleFrameApplied;
        if (_trail != null)
        {
            if (Application.isPlaying)
                Object.Destroy(_trail.gameObject);
            else
                Object.DestroyImmediate(_trail.gameObject);
            _trail = null;
        }
        if (_captureCamera != null)
        {
            if (Application.isPlaying)
                Object.Destroy(_captureCamera.gameObject);
            else
                Object.DestroyImmediate(_captureCamera.gameObject);
            _captureCamera = null;
        }
        foreach (Camera camera in DisabledCameras)
        {
            if (camera != null)
                camera.enabled = true;
        }
        DisabledCameras.Clear();
        Time.captureDeltaTime = _previousCaptureDeltaTime;
        Application.runInBackground = _previousRunInBackground;
        if (_player != null)
            _player.Release();
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[SwordSlashEffectVerification] " + result);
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
        Debug.Log("[SwordSlashEffectVerification] " + line);
    }

    private static void ApplyModule()
    {
        _test.ApplyModule();
        Require(_test.Sword != null, "SwordWeapon exists");
        Require(_test.EffectPlayer != null, "#150 SwordSlashEffectPlayer exists");
        Require(_test.EffectPlayer.InstanceCount == 3, "three slash instances");
    }

    private static void HandleFrameApplied(ControllerRecordingPlayer player)
    {
        if (_detector != null && _detector.BladeTip != null && _detector.BladeRoot != null)
        {
            BladeSamples.Add(new BladeSample(
                Time.frameCount,
                player.CurrentTime,
                _detector.BladeRoot.position,
                _detector.BladeTip.position));
        }

        for (int i = Captures.Count - 1; i >= 0; i--)
        {
            CaptureRequest request = Captures[i];
            if (Time.frameCount < request.TargetFrame)
                continue;

            DrawTrail(request.Time);
            ScreenCapture.CaptureScreenshot(request.Path);
            Captures.RemoveAt(i);
            _trail.gameObject.SetActive(false);
        }
    }

    private static void HandleHitLanded(SwordHit hit)
    {
        SegmentHits.Add(new HitRecord(hit, Time.frameCount, _player.CurrentTime));
    }

    private static void HandleEffectPlayed(SwordHit hit, NormalSlashEffect effect)
    {
        SegmentEffects.Add(new EffectRecord(hit, effect, Time.frameCount, _player.CurrentTime));
        if (!_captureReplay || !_activeCaptureCandidate.Matches(_currentSegmentLabel, hit))
            return;

        float angle = _activeCaptureCandidate.Angle;
        string fileName =
            $"{_currentSegmentLabel}-{TargetLabel(hit.Target)}-angle{angle:0.0}";
        foreach (int offset in new[] { 0, 2, 4, 8 })
        {
            string path = Path.Combine(_outputDirectory, fileName + $"-frame+{offset}.png");
            if (offset == 0)
            {
                // 命中が区間末尾でも +0 を欠落させない。エフェクト配置直後の同一フレームを撮る。
                DrawTrail(_player.CurrentTime);
                ScreenCapture.CaptureScreenshot(path);
                _trail.gameObject.SetActive(false);
                continue;
            }
            Captures.Add(new CaptureRequest(hit, _player.CurrentTime, Time.frameCount + offset, path));
        }
        _activeCaptureCandidate = default;
    }

    private static IEnumerator PlaySegment(RecordingSegment segment, List<string> table)
    {
        _currentSegmentLabel = segment.Label;
        SegmentHits.Clear();
        SegmentEffects.Clear();
        BladeSamples.Clear();
        _test.ResetTargets();
        _test.BeginSegmentObservation();
        _player.PlaySegment(segment.Kind, segment.Index);

        int frames = 0;
        while (_player.State != ControllerRecordingPlayer.PlaybackState.Holding)
        {
            yield return NextFrame();
            Require(++frames < _player.SampleRate * 20, segment.Label + " timeout");
        }

        int captureWait = 0;
        while (Captures.Count > 0 && captureWait++ < 20)
            yield return NextFrame();
        Require(Captures.Count == 0, segment.Label + " screenshot capture did not finish");
        Expect(segment, _test.HitCounts(), table);
        if (_currentPass == 0)
        {
            BaselineHits[segment.Label] = SegmentHits
                .Select(hit => new FilteredHit(TargetLabel(hit.Hit.Target), hit.Hit.Swing.EdgeAlignmentCos))
                .ToList();
        }
    }

    private static void Expect(RecordingSegment segment, int[] hits, List<string> table)
    {
        int totalHits = SegmentHits.Count;
        int effectCount = SegmentEffects.Count;
        Require(effectCount == totalHits, $"{segment.Label} effect/hit count {effectCount} != {totalHits}");

        if (!_player.IsInputAvailable("RightTriggerHeld"))
            Record($"skip {segment.Label} right-trigger injection (#204 pending)");

        foreach (HitRecord hit in SegmentHits)
        {
            Require(
                _detector.EdgeAlignmentThreshold < 0f
                    || hit.Hit.Swing.EdgeAlignmentCos >= _detector.EdgeAlignmentThreshold - 0.0001f,
                $"{segment.Label} hit edge cos {hit.Hit.Swing.EdgeAlignmentCos:F3}");
        }

        float maxSurfaceDistance = 0f;
        float maxPlaneAngle = 0f;
        var warnings = new List<string>();
        foreach (EffectRecord effect in SegmentEffects)
        {
            float surfaceDistance = SurfaceDistance(effect);
            float planeAngle = PlaneAngle(effect);
            maxSurfaceDistance = Mathf.Max(maxSurfaceDistance, surfaceDistance);
            maxPlaneAngle = Mathf.Max(maxPlaneAngle, planeAngle);
            if (surfaceDistance > SurfaceDistanceWarning)
                warnings.Add($"WARN {segment.Label} target={TargetLabel(effect.Hit.Target)} surface={surfaceDistance:F3}m");
            if (planeAngle > PlaneAngleWarning)
                warnings.Add($"WARN {segment.Label} target={TargetLabel(effect.Hit.Target)} angle={planeAngle:F1}deg");
        }
        Require(
            !SegmentHits
                .GroupBy(hit => new SwingTargetKey(hit.Hit.SwingId, hit.Hit.Target))
                .Any(group => group.Count() > 1),
            $"{segment.Label} duplicate target hit in one swing");

        string cosValues = string.Join(",", SegmentHits.Select(hit => hit.Hit.Swing.EdgeAlignmentCos.ToString("F3")));
        string line =
            $"{segment.Label} hits={totalHits} effects={effectCount} "
            + $"surfaceMax={maxSurfaceDistance:F3} angleMax={maxPlaneAngle:F1} cos={cosValues}";
        Record(line);
        table.Add(line);
        foreach (string warning in warnings)
        {
            Record(warning);
            table.Add(warning);
        }
        if (_currentPass == 0)
        {
            BaselineCandidates[segment.Label] = SegmentEffects
                .Select(effect => new CaptureCandidate(
                    segment.Label,
                    effect.Hit,
                    PlaneAngle(effect)))
                .ToList();
        }
    }

    private static IEnumerator Verify()
    {
        int readyFrames = 0;
        while (GameManager.Instance == null || GameManager.Instance.Phase != GamePhase.InStage)
        {
            yield return NextFrame();
            Require(++readyFrames < _player.SampleRate * 5, "InStage startup");
        }
        Vector3 rigPosition = _player.ReferenceFrame.position;
        ApplyModule();
        yield return NextFrame();

        List<RecordingSegment> segments = _player.TriggerSegments.Concat(_player.SwingSegments).ToList();
        Require(segments.Count > 0, "segments");
        var passes = new List<List<string>>();
        int sceneObjects = -1;
        for (int pass = 0; pass < 2; pass++)
        {
            _currentPass = pass;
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
            Require(passes[0][i] == passes[1][i], "deterministic " + i);
        Require(
            passes[0].Any(line => line.Contains("effects=") && !line.Contains("effects=0 surfaceMax=0.000 angleMax=0.0 cos=")),
            "at least one hit effect observed");
        Require(Vector3.Distance(rigPosition, _player.ReferenceFrame.position) < 0.001f, "player rig stayed still");
        File.WriteAllLines(Path.Combine(_outputDirectory, "segment-hits.txt"), passes[0]);

        PrepareCaptureCamera();
        var selectedCaptures = BaselineCandidates.Values
            .SelectMany(candidates => candidates)
            .OrderBy(candidate => candidate.Angle)
            .Take(2)
            .Concat(new[]
            {
                BaselineCandidates["Swing#16"].OrderByDescending(candidate => candidate.Angle).First(),
                BaselineCandidates["Swing#6"].OrderByDescending(candidate => candidate.Angle).First(),
                BaselineCandidates["Swing#26"].OrderByDescending(candidate => candidate.Angle).First(),
            })
            .GroupBy(candidate => candidate.Key)
            .Select(group => group.First())
            .ToList();
        _captureReplay = true;
        _currentPass = 5;
        foreach (CaptureCandidate candidate in selectedCaptures)
        {
            _activeCaptureCandidate = candidate;
            RecordingSegment segment = segments.First(item => item.Label == candidate.SegmentLabel);
            var captureTable = new List<string>();
            yield return PlaySegment(segment, captureTable);
            Require(Captures.Count == 0, candidate.Key + " screenshots");
        }
        _activeCaptureCandidate = default;
        _captureReplay = false;
        File.WriteAllText(
            Path.Combine(_outputDirectory, "capture-selection.txt"),
            string.Join(Environment.NewLine, selectedCaptures.Select(candidate => candidate.Key)));

        float originalThreshold = _detector.EdgeAlignmentThreshold;
        _detector.EdgeAlignmentThreshold = -1f;
        var filteredLines = new List<string>
        {
            "刃筋判定を無効化した比較（閾値=-1）",
        };
        _currentPass = 2;
        foreach (RecordingSegment segment in segments)
        {
            var ignored = new List<string>();
            yield return PlaySegment(segment, ignored);
            List<FilteredHit> baseline = BaselineHits[segment.Label];
            var current = SegmentHits
                .Select(hit => new FilteredHit(TargetLabel(hit.Hit.Target), hit.Hit.Swing.EdgeAlignmentCos))
                .ToList();
            foreach (FilteredHit hit in current)
            {
                if (!baseline.Any(expected => expected.Target == hit.Target))
                    filteredLines.Add($"{segment.Label} target={hit.Target} cos={hit.Cos:F3}");
            }
        }
        _detector.EdgeAlignmentThreshold = originalThreshold;
        File.WriteAllLines(Path.Combine(_outputDirectory, "edge-filtered.txt"), filteredLines);
        Record($"edge-filtered entries={filteredLines.Count - 1}");

        Quaternion originalRotation = _player.ReferenceFrame.localRotation;
        Quaternion rotationDelta = Quaternion.Euler(0f, 90f, 0f);
        Vector3 rotationCenter = _player.ReferenceFrame.position;
        var originalTargetTransforms = _test.Targets
            .Where(target => target != null)
            .ToDictionary(target => target, target => (target.transform.position, target.transform.rotation));
        _player.ReferenceFrame.localRotation =
            originalRotation * rotationDelta;
        foreach (KeyValuePair<WeaponModuleTestTarget, (Vector3 position, Quaternion rotation)> pair in originalTargetTransforms)
        {
            pair.Key.transform.position =
                rotationCenter + rotationDelta * (pair.Value.position - rotationCenter);
            pair.Key.transform.rotation = rotationDelta * pair.Value.rotation;
        }
        var rotatedLines = new List<string>();
        _currentPass = 3;
        foreach (RecordingSegment segment in segments)
        {
            var table = new List<string>();
            yield return PlaySegment(segment, table);
            string measurement = table.FirstOrDefault(line => line.StartsWith(segment.Label + " hits="));
            rotatedLines.Add(measurement ?? segment.Label + " missing");
        }
        _player.Release();
        yield return NextFrame();
        _player.ReferenceFrame.localRotation = originalRotation;
        foreach (KeyValuePair<WeaponModuleTestTarget, (Vector3 position, Quaternion rotation)> pair in originalTargetTransforms)
        {
            pair.Key.transform.position = pair.Value.position;
            pair.Key.transform.rotation = pair.Value.rotation;
        }
        var baselineLines = passes[0]
            .Where(line => line.Contains(" hits=") && !line.StartsWith("WARN ", StringComparison.Ordinal))
            .ToList();
        Require(rotatedLines.Count == baselineLines.Count, "rotated segment count");
        for (int i = 0; i < baselineLines.Count; i++)
            Require(rotatedLines[i] == baselineLines[i], "reference-frame rotation " + segments[i].Label);
        Record("rotation Y90 PASS");

        FieldInfo maxHpField = typeof(WeaponModuleTestTarget).GetField(
            "_maxHp",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Require(maxHpField != null, "test target max HP field");
        var savedMaxHp = new Dictionary<WeaponModuleTestTarget, float>();
        foreach (WeaponModuleTestTarget target in _test.Targets)
        {
            if (target == null)
                continue;
            savedMaxHp[target] = target.MaxHp;
            maxHpField.SetValue(target, 1f);
        }
        _currentPass = 4;
        var defeatTable = new List<string>();
        yield return PlaySegment(segments.First(segment => segment.Label == "TriggerHold#1"), defeatTable);
        Require(
            SegmentHits.Count > 0 &&
            SegmentHits.All(hit => hit.Hit.Target is WeaponModuleTestTarget target && target.Hp <= 0f),
            "defeat hit was observed");
        Require(
            SegmentHits.All(hit => hit.Hit.NearSurfacePoint.sqrMagnitude > 0.000001f),
            "defeat near-surface point was cached before TakeDamage");
        foreach (KeyValuePair<WeaponModuleTestTarget, float> pair in savedMaxHp)
        {
            maxHpField.SetValue(pair.Key, pair.Value);
            pair.Key.ResetTarget();
        }
        Record("defeat condition PASS");
    }

    private static float SurfaceDistance(EffectRecord effect)
    {
        Vector3 outerEdge = effect.Effect.transform.TransformPoint(
            Vector3.up * NormalSlashEffect.WhiteCoreOuterRadiusRatio);
        return Vector3.Distance(outerEdge, effect.Hit.NearSurfacePoint);
    }

    private static void PrepareCaptureCamera()
    {
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera != null && camera.enabled)
            {
                camera.enabled = false;
                DisabledCameras.Add(camera);
            }
        }

        GameObject cameraObject = new GameObject("SwordSlashVerificationCaptureCamera");
        cameraObject.transform.SetParent(_player.ReferenceFrame, false);
        cameraObject.transform.localPosition = new Vector3(0f, 1.6f, -4f);
        cameraObject.transform.localRotation = Quaternion.identity;
        _captureCamera = cameraObject.AddComponent<Camera>();
        _captureCamera.enabled = true;
        _captureCamera.clearFlags = CameraClearFlags.Skybox;
        _captureCamera.cullingMask = -1;
    }

    private static void RenameCaptureFiles(string segmentLabel)
    {
        foreach (EffectRecord effect in SegmentEffects)
        {
            string targetLabel = TargetLabel(effect.Hit.Target);
            string prefix = $"{segmentLabel}-{targetLabel}-angle180.0-";
            string replacement = $"{segmentLabel}-{targetLabel}-angle{PlaneAngle(effect):0.0}-";
            foreach (string path in Directory.GetFiles(_outputDirectory, prefix + "*.png"))
            {
                string destination = Path.Combine(
                    _outputDirectory,
                    Path.GetFileName(path).Replace(prefix, replacement));
                if (!File.Exists(destination))
                    File.Move(path, destination);
            }
        }
    }

    private static float PlaneAngle(EffectRecord effect)
    {
        int index = FindBladeSample(effect.Time);
        if (index < 3 || index + 3 >= BladeSamples.Count)
            return 180f;

        Vector3 trajectoryNormal = FitPlaneNormal(index);
        if (trajectoryNormal.sqrMagnitude <= 0.000001f)
            return 180f;

        float angle = Vector3.Angle(effect.Effect.transform.forward, trajectoryNormal.normalized);
        return Mathf.Min(angle, 180f - angle);
    }

    private static Vector3 FitPlaneNormal(int centerIndex)
    {
        Vector3 center = Vector3.zero;
        for (int i = -3; i <= 3; i++)
        {
            center += BladeSamples[centerIndex + i].Root;
            center += BladeSamples[centerIndex + i].Tip;
        }
        center /= 14f;

        float[,] covariance =
        {
            { 0f, 0f, 0f },
            { 0f, 0f, 0f },
            { 0f, 0f, 0f },
        };
        for (int i = -3; i <= 3; i++)
        {
            AddCovariance(BladeSamples[centerIndex + i].Root - center, covariance);
            AddCovariance(BladeSamples[centerIndex + i].Tip - center, covariance);
        }

        covariance[1, 0] = covariance[0, 1];
        covariance[2, 0] = covariance[0, 2];
        covariance[2, 1] = covariance[1, 2];

        float[,] eigenvectors =
        {
            { 1f, 0f, 0f },
            { 0f, 1f, 0f },
            { 0f, 0f, 1f },
        };
        for (int iteration = 0; iteration < 16; iteration++)
        {
            int p = 0;
            int q = 1;
            if (Mathf.Abs(covariance[0, 2]) > Mathf.Abs(covariance[p, q]))
            {
                p = 0;
                q = 2;
            }
            if (Mathf.Abs(covariance[1, 2]) > Mathf.Abs(covariance[p, q]))
            {
                p = 1;
                q = 2;
            }
            if (Mathf.Abs(covariance[p, q]) < 0.000001f)
                break;

            float angle = 0.5f * Mathf.Atan2(
                2f * covariance[p, q],
                covariance[q, q] - covariance[p, p]);
            float c = Mathf.Cos(angle);
            float s = Mathf.Sin(angle);
            for (int k = 0; k < 3; k++)
            {
                float apk = covariance[p, k];
                float aqk = covariance[q, k];
                covariance[p, k] = c * apk - s * aqk;
                covariance[q, k] = s * apk + c * aqk;
            }
            for (int k = 0; k < 3; k++)
            {
                float akp = covariance[k, p];
                float akq = covariance[k, q];
                covariance[k, p] = c * akp - s * akq;
                covariance[k, q] = s * akp + c * akq;
            }
            for (int k = 0; k < 3; k++)
            {
                float vkp = eigenvectors[k, p];
                float vkq = eigenvectors[k, q];
                eigenvectors[k, p] = c * vkp - s * vkq;
                eigenvectors[k, q] = s * vkp + c * vkq;
            }
        }

        int smallest = 0;
        if (covariance[1, 1] < covariance[smallest, smallest])
            smallest = 1;
        if (covariance[2, 2] < covariance[smallest, smallest])
            smallest = 2;
        return new Vector3(
            eigenvectors[0, smallest],
            eigenvectors[1, smallest],
            eigenvectors[2, smallest]).normalized;
    }

    private static void AddCovariance(Vector3 d, float[,] covariance)
    {
        covariance[0, 0] += d.x * d.x;
        covariance[0, 1] += d.x * d.y;
        covariance[0, 2] += d.x * d.z;
        covariance[1, 1] += d.y * d.y;
        covariance[1, 2] += d.y * d.z;
        covariance[2, 2] += d.z * d.z;
    }

    private static int FindBladeSample(float time)
    {
        int best = -1;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < BladeSamples.Count; i++)
        {
            float distance = Mathf.Abs(BladeSamples[i].Time - time);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }
        return best;
    }

    private static void CreateTrailRenderer()
    {
        GameObject go = new GameObject("SwordSlashVerificationTrail");
        go.SetActive(false);
        _trail = go.AddComponent<LineRenderer>();
        _trail.useWorldSpace = true;
        _trail.positionCount = 7;
        _trail.startWidth = 0.012f;
        _trail.endWidth = 0.012f;
        _trail.startColor = Color.yellow;
        _trail.endColor = Color.red;
        Shader shader = Shader.Find("Unlit/Color");
        if (shader != null)
            _trail.material = new Material(shader);
    }

    private static void DrawTrail(float time)
    {
        int index = FindBladeSample(time);
        if (index < 3 || index + 3 >= BladeSamples.Count)
            return;

        _trail.gameObject.SetActive(true);
        for (int i = -3; i <= 3; i++)
            _trail.SetPosition(i + 3, BladeSamples[index + i].Tip);
    }

    private static string TargetLabel(IDamageable target)
    {
        return target is Component component ? component.gameObject.name : "target";
    }

    private readonly struct SwingTargetKey : IEquatable<SwingTargetKey>
    {
        public SwingTargetKey(int swingId, IDamageable target)
        {
            SwingId = swingId;
            Target = target;
        }

        public int SwingId { get; }
        public IDamageable Target { get; }
        public bool Equals(SwingTargetKey other) =>
            SwingId == other.SwingId && ReferenceEquals(Target, other.Target);
        public override bool Equals(object obj) => obj is SwingTargetKey other && Equals(other);
        public override int GetHashCode() =>
            (SwingId * 397) ^ (Target != null ? Target.GetHashCode() : 0);
    }

    private readonly struct BladeSample
    {
        public BladeSample(int frame, float time, Vector3 root, Vector3 tip)
        {
            Frame = frame;
            Time = time;
            Root = root;
            Tip = tip;
        }

        public int Frame { get; }
        public float Time { get; }
        public Vector3 Root { get; }
        public Vector3 Tip { get; }
    }

    private readonly struct FilteredHit
    {
        public FilteredHit(string target, float cos)
        {
            Target = target;
            Cos = cos;
        }

        public string Target { get; }
        public float Cos { get; }
    }

    private readonly struct CaptureCandidate
    {
        public CaptureCandidate(string segmentLabel, SwordHit hit, float angle)
        {
            SegmentLabel = segmentLabel;
            Target = hit.Target;
            TargetName = TargetLabel(hit.Target);
            SwingId = hit.SwingId;
            Angle = angle;
        }

        public string SegmentLabel { get; }
        public IDamageable Target { get; }
        public string TargetName { get; }
        public int SwingId { get; }
        public float Angle { get; }
        public string Key => $"{SegmentLabel}-{TargetName}-angle{Angle:0.0}";

        public bool Matches(string segmentLabel, SwordHit hit)
        {
            return segmentLabel == SegmentLabel &&
                   ReferenceEquals(Target, hit.Target);
        }
    }

    private readonly struct HitRecord
    {
        public HitRecord(SwordHit hit, int frame, float time)
        {
            Hit = hit;
            Frame = frame;
            Time = time;
        }

        public SwordHit Hit { get; }
        public int Frame { get; }
        public float Time { get; }
    }

    private readonly struct EffectRecord
    {
        public EffectRecord(SwordHit hit, NormalSlashEffect effect, int frame, float time)
        {
            Hit = hit;
            Effect = effect;
            Frame = frame;
            Time = time;
        }

        public SwordHit Hit { get; }
        public NormalSlashEffect Effect { get; }
        public int Frame { get; }
        public float Time { get; }
    }

    private readonly struct CaptureRequest
    {
        public CaptureRequest(SwordHit hit, float time, int targetFrame, string path)
        {
            Hit = hit;
            Time = time;
            TargetFrame = targetFrame;
            Path = path;
        }

        public SwordHit Hit { get; }
        public float Time { get; }
        public int TargetFrame { get; }
        public string Path { get; }
    }
}
