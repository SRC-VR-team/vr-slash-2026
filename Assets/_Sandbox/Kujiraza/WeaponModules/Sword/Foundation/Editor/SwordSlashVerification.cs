using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// #150 フェーズ4 の検証。SwordSlashGameplayTest を開いて Play Mode に入ってから実行する。
/// 6種類の振りで「振り始めの回数・当たり・エフェクトの数」を記録し、
/// 命中直後のフレームを RenderTexture に描いて PNG に残す。
/// エフェクトは命中時だけ出る（bfa2a5b 以降の仕様）。配置は EffectPlayed の瞬間に数値で確かめる。
/// 実行方法: メニュー Tools/Weapon Modules/Verify Sword Slash (Play Mode)
/// </summary>
public static class SwordSlashVerification
{
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Evidence = new List<string>();

    private static SwordSlashGameplayTestController _test;
    private static SwordSwingTestDriver _driver;
    private static SwordSwingDetector _detector;
    private static SwordSlashEffectPlayer _effectPlayer;
    private static Camera _camera;
    private static string _outputDirectory;
    private static string _imageDirectory;
    private static int _failures;
    private static int _placements;
    private static Vector3 _lastPlacedRoot;
    private static float _lastPlacedTime;
    private static NormalSlashEffect _lastPlacedEffect;
    private static bool _previousRunInBackground;

    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify Sword Slash (Play Mode)")]
    public static void RunFromMenu()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        Run(Path.Combine(projectRoot, "Temp/AgentVerify/results"));
    }

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException(
                "Open SwordSlashGameplayTest and enter Play Mode first.");

        _test = Object.FindAnyObjectByType<SwordSlashGameplayTestController>();
        if (_test == null)
            throw new InvalidOperationException("Sword Slash Sandbox is not loaded.");

        _driver = _test.Driver;
        _detector = _test.Detector;
        _effectPlayer = _test.EffectPlayer;
        _camera = _test.ViewCamera;
        if (_driver == null || _detector == null || _effectPlayer == null || _camera == null)
            throw new InvalidOperationException("Sword Slash Sandbox references are incomplete.");

        _outputDirectory = outputDirectory;
        _imageDirectory = Path.Combine(outputDirectory, "png");
        Directory.CreateDirectory(_imageDirectory);
        // Editor が非フォーカスでも Play が進むようにする（非フォーカスだとプレイヤーループが止まる）。
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        Evidence.Clear();
        _failures = 0;
        Result = "Running";
        _placements = 0;
        _effectPlayer.EffectPlayed += HandleEffectPlayed;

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
                    Finish(_failures == 0 ? "PASS" : "FAIL: " + _failures + " check(s) failed");
            }
            else if (Steps.Peek().Current is IEnumerator nested)
            {
                Steps.Push(nested);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Finish("FAIL: " + exception);
        }
    }

    private static void Finish(string result)
    {
        EditorApplication.update -= Tick;
        Steps.Clear();
        if (_effectPlayer != null)
            _effectPlayer.EffectPlayed -= HandleEffectPlayed;
        Time.timeScale = 1f;
        Application.runInBackground = _previousRunInBackground;
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "SwordSlashVerification.txt"), Evidence);
        Debug.Log("[SwordSlashVerification] " + result);
    }

    private static IEnumerator Verify()
    {
        yield return Wait(0.5f);
        Check(
            _effectPlayer.InstanceCount == 3,
            "エフェクトのインスタンスが3個で始まる (actual=" + _effectPlayer.InstanceCount + ")");
        Evidence.Add(
            "axis note: 刃筋（峰→刃）の向きへ振ったときだけ振りとして数える（逆向きは数えない）。"
            + "速度は船（MotionReference）に対する相対速度（A1）。");

        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Vertical, true);
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Horizontal, true);
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Diagonal, true);
        // 峰側から振る逆向きは、刃筋判定で振りにならない。
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Reverse, false);
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Slow, false);
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Static, false);

        yield return CheckPhaseGating();
        yield return CheckShipMotion();
        yield return CheckPhaseChangeWhileDisabled();
        yield return CheckInstanceStability();
    }

    /// <summary>1つの振り方を実行して記録する。expectedSwing は振り始めが期待されるか。</summary>
    private static IEnumerator MeasurePattern(
        SwordSwingTestDriver.SwingPattern pattern,
        bool expectedSwing)
    {
        Evidence.Add("---- pattern " + pattern + " ----");
        _driver.SetPattern(pattern);
        _test.ResetTargets();
        _test.AlignRange();
        _test.ResetCounters();
        yield return Wait(0.4f);

        Capture("rest_" + pattern);

        int startsBefore = _test.SwingStartCount;
        int placementsBefore = _placements;
        _test.SwingNow();

        float deadline = Time.time + 2.5f;
        while (_test.SwingStartCount == startsBefore && Time.time < deadline)
            yield return null;

        bool started = _test.SwingStartCount > startsBefore;
        Evidence.Add(
            "  swingStarted=" + started
            + " expected=" + expectedSwing
            + " starts=" + (_test.SwingStartCount - startsBefore));
        Check(started == expectedSwing, pattern + ": 振り始めの回数が期待どおり");

        if (started)
        {
            yield return CaptureSwingFrame(pattern.ToString(), placementsBefore, false);
        }

        yield return Wait(1.2f);

        int hits = TotalHits();
        int placements = _placements - placementsBefore;
        Evidence.Add("  after: " + _test.BuildReport().Replace('\n', ' '));
        Check(placements == hits, pattern + ": エフェクトは命中ごとに1回 (effects=" + placements + " hits=" + hits + ")");
        if (expectedSwing)
        {
            Check(hits >= 1, pattern + ": 的のどれかに1回以上当たる (hits=" + hits + ")");
            Check(NoTargetHitTwice(), pattern + ": 同じ振りで同じ的に2回当たっていない");
            if (_test.StartSweepReferenceMove > 0.0005f)
            {
                // A3: 開始フレームの掃引の始点は、前フレームより1フレームぶん手前にある。
                float sweepRatio = _test.FirstSweepLength / _test.LaterSweepAverage;
                Evidence.Add(
                    "  sweep startGap=" + _test.StartSweepGapFromPreviousFrame.ToString("F3")
                    + " prevFrameMove=" + _test.StartSweepReferenceMove.ToString("F3")
                    + " first/later=" + sweepRatio.ToString("F2"));
                Check(
                    _test.StartSweepGapFromPreviousFrame > _test.StartSweepReferenceMove * 0.5f,
                    pattern + ": 開始フレームの掃引が前フレームより手前から始まっている（A3）");
            }
        }
        else
        {
            Check(hits == 0, pattern + ": 当たらない (hits=" + hits + ")");
        }
    }

    /// <summary>命中でエフェクトが置かれるのを待ち、少し進めてから1枚撮る。</summary>
    private static IEnumerator CaptureSwingFrame(string label, int placementsBefore, bool checkEffectFollowsShip)
    {
        float deadline = Time.time + 1.5f;
        while (_placements == placementsBefore && Time.time < deadline)
            yield return null;
        if (_placements == placementsBefore)
        {
            Check(false, label + ": 命中でエフェクトが置かれる");
            yield break;
        }

        float placedAt = Time.time;
        while (Time.time - placedAt < 0.1f)
            yield return null;

        float previousScale = Time.timeScale;
        Time.timeScale = 0f;
        if (checkEffectFollowsShip)
            CheckEffectFollowsShip();
        Capture("slash_" + label);
        Time.timeScale = previousScale;
    }

    private static IEnumerator CheckPhaseGating()
    {
        Evidence.Add("---- phase gating ----");
        if (GameManager.Instance == null)
        {
            Check(false, "GameManager がある");
            yield break;
        }

        if (GameManager.Instance.Phase == GamePhase.InStage)
            _test.TogglePhase();

        // GameOver 経由で Title へ落ちるまで待つ（GameOver の演出は自動で進む）。
        float deadline = Time.time + 6f;
        while (GameManager.Instance.Phase == GamePhase.InStage && Time.time < deadline)
            yield return null;
        yield return Wait(0.3f);
        Evidence.Add("  phase=" + GameManager.Instance.Phase);
        Check(GameManager.Instance.Phase != GamePhase.InStage, "InStage を抜けた");

        _driver.SetPattern(SwordSwingTestDriver.SwingPattern.Vertical);
        _test.ResetCounters();
        _test.ResetTargets();
        _test.SwingNow();
        yield return Wait(1.2f);

        Evidence.Add("  out-of-stage: " + _test.BuildReport().Replace('\n', ' '));
        Check(_test.SwingStartCount == 0, "InStage 以外では振り始めが0回");
        Check(_effectPlayer.PlayingCount == 0, "InStage 以外ではエフェクトが出ない");

        _test.TogglePhase();
        yield return Wait(0.4f);
        Check(GameManager.Instance.Phase == GamePhase.InStage, "InStage へ戻る");
    }

    private static IEnumerator CheckInstanceStability()
    {
        Evidence.Add("---- 連続実行と無効化 ----");
        _driver.SetPattern(SwordSwingTestDriver.SwingPattern.Vertical);
        _test.AlignRange();
        _test.ResetCounters();

        for (int i = 0; i < 3; i++)
        {
            _test.ResetTargets();
            _test.SwingNow();
            yield return Wait(1.0f);
        }
        Evidence.Add("  3連続: instances=" + _effectPlayer.InstanceCount
            + " instancesMax=" + _test.MaxInstanceCount
            + " playingMax=" + _test.MaxPlayingEffects);
        Check(_effectPlayer.InstanceCount == 3, "3連続でもインスタンスは3個");

        // 剣を無効化 → 有効化
        GameObject sword = _detector.gameObject;
        sword.SetActive(false);
        yield return Wait(0.3f);
        _test.ResetCounters();
        sword.SetActive(true);
        yield return Wait(0.4f);
        _test.SwingNow();
        yield return Wait(1.0f);
        Evidence.Add("  無効化→有効化: instances=" + _effectPlayer.InstanceCount
            + " starts=" + _test.SwingStartCount
            + " instancesMax=" + _test.MaxInstanceCount);
        Check(_effectPlayer.InstanceCount == 3, "無効化→有効化でもインスタンスは3個");
        Check(_test.SwingStartCount >= 1, "無効化→有効化のあとも振りを検出する");
        Check(
            _effectPlayer.InstancesParent != null && _effectPlayer.InstancesParent == _driver.MotionReference,
            "エフェクトのインスタンスの親が船側の基準 ("
                + (_effectPlayer.InstancesParent != null ? _effectPlayer.InstancesParent.name : "null") + ")");

        _test.ResetCounters();
        _test.AlignRange();
        _test.SwingNow();
        yield return Wait(1.0f);
        Check(_test.MaxInstanceCount == 3, "振り直してもインスタンスは3個のまま");
    }

    /// <summary>
    /// A1: 船が動いても、船の移動そのものを振りと数えないこと。
    /// 刃の切れ味（Tip.forward）が船の進行方向（+Z）を向いたまま静止させて確かめる。
    /// </summary>
    private static IEnumerator CheckShipMotion()
    {
        Evidence.Add("---- 船の移動（A1） ----");
        _driver.SetPattern(SwordSwingTestDriver.SwingPattern.Vertical);
        _test.AlignRange();
        _test.ResetCounters();
        _test.ResetTargets();
        _test.SetShipSpeed(5f);
        yield return Wait(1.5f);

        Evidence.Add("  移動中に静止: " + _test.BuildReport().Replace('\n', ' '));
        Check(_test.SwingStartCount == 0, "船が動いても、振っていなければ振り始め0回");
        Check(_test.MaxPlayingEffects == 0, "船が動いても、振っていなければエフェクト0");
        Check(TotalHits() == 0, "船が動いても、振っていなければ当たらない");

        _test.ResetCounters();
        _test.ResetTargets();
        _test.AlignRange();
        int placementsBefore = _placements;
        _test.SwingNow();
        float deadline = Time.time + 2.5f;
        while (_test.SwingStartCount == 0 && Time.time < deadline)
            yield return null;
        bool started = _test.SwingStartCount > 0;
        Check(started, "移動中でも速く振れば検出する");
        if (started)
            yield return CaptureSwingFrame("moving", placementsBefore, true);

        yield return Wait(1.2f);
        Evidence.Add("  移動中に振り: " + _test.BuildReport().Replace('\n', ' '));
        Check(_test.SwingStartCount == 1, "移動中の速い振りは1回だけ検出する");
        Check(TotalHits() >= 1, "移動中でも的へ当たる");

        _test.SetShipSpeed(0f);
        yield return Wait(0.4f);
    }

    /// <summary>
    /// A2: Title 中に剣を無効化 → InStage になってから有効化 → 振ると、ダメージもエフェクトも出ること。
    /// （無効中にフェーズが変わっても、状態が古いまま残らない）
    /// </summary>
    private static IEnumerator CheckPhaseChangeWhileDisabled()
    {
        Evidence.Add("---- 無効中のフェーズ変更（A2） ----");
        if (GameManager.Instance == null)
        {
            Check(false, "GameManager がある");
            yield break;
        }

        GameObject sword = _detector.gameObject;
        if (GameManager.Instance.Phase != GamePhase.InStage)
        {
            _test.TogglePhase();
            yield return Wait(0.4f);
        }

        sword.SetActive(false);
        yield return Wait(0.3f);

        _test.TogglePhase();
        float deadline = Time.time + 6f;
        while (GameManager.Instance.Phase == GamePhase.InStage && Time.time < deadline)
            yield return null;
        yield return Wait(0.3f);
        Evidence.Add("  無効中のフェーズ: " + GameManager.Instance.Phase);
        Check(GameManager.Instance.Phase != GamePhase.InStage, "剣を無効にしたまま InStage を抜けた");

        _test.TogglePhase();
        yield return Wait(0.5f);
        Evidence.Add("  有効化前のフェーズ: " + GameManager.Instance.Phase);
        Check(GameManager.Instance.Phase == GamePhase.InStage, "InStage へ戻った");

        sword.SetActive(true);
        yield return Wait(0.4f);

        _driver.SetPattern(SwordSwingTestDriver.SwingPattern.Vertical);
        _test.AlignRange();
        _test.ResetCounters();
        _test.ResetTargets();
        _test.SwingNow();
        yield return Wait(1.2f);
        Evidence.Add("  有効化後に振り: " + _test.BuildReport().Replace('\n', ' '));
        Check(_test.SwingStartCount >= 1, "有効化後に振りを検出する");
        Check(TotalHits() >= 1, "有効化後にダメージが入る（A2）");
        Check(_test.MaxPlayingEffects >= 1, "有効化後にエフェクトが出る（A2）");
    }

    /// <summary>船が動いているとき、エフェクトが船についてきているか（置き去りになっていないか）。</summary>
    private static void CheckEffectFollowsShip()
    {
        // 1回の振りで複数の的に当たると後から置かれる分もあるので、最後に置いたものを見る。
        NormalSlashEffect playing = _lastPlacedEffect;
        if (playing == null || !playing.IsPlaying)
        {
            Check(false, "船の移動中: 再生中のエフェクトがある");
            return;
        }

        Transform effect = playing.transform;
        float movedWithShip = Vector3.Distance(effect.position, _lastPlacedRoot);
        float distanceFromBlade = Vector3.Distance(effect.position, _test.BladeRoot.position);
        float expectedTravel = Mathf.Abs(_test.ShipSpeed) * (Time.time - _lastPlacedTime);
        Evidence.Add(string.Format(
            CultureInfo.InvariantCulture,
            "  moving effect: parent={0} |effect-置いた位置|={1:F3} |effect-いまの刃元|={2:F3} 船の移動見込み={3:F3}",
            effect.parent != null ? effect.parent.name : "null",
            movedWithShip,
            distanceFromBlade,
            expectedTravel));
        Check(
            effect.parent != null && effect.parent == _driver.MotionReference,
            "船の移動中: エフェクトの親が船側の基準");
        Check(
            movedWithShip > expectedTravel * 0.5f,
            "船の移動中: エフェクトが置いた場所に取り残されていない");
        Check(
            distanceFromBlade < 0.2f,
            "船の移動中: エフェクトが刃のそばに残っている");
    }

    private static void Capture(string name)
    {
        const int width = 1280;
        const int height = 720;
        RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        RenderTexture previousTarget = _camera.targetTexture;
        _camera.targetTexture = target;
        _camera.Render();
        _camera.targetTexture = previousTarget;

        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = target;
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        texture.Apply();
        RenderTexture.active = previousActive;

        string path = Path.Combine(_imageDirectory, name + ".png");
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Evidence.Add("  png " + name + " bright=" + BrightPixelCount(texture) + "/" + (width * height));

        RenderTexture.ReleaseTemporary(target);
        Object.Destroy(texture);
    }

    /// <summary>
    /// 命中でエフェクトが置かれた瞬間に、SwordSlashEffectPlayer の仕様どおりの姿勢かを数値で確かめる。
    /// b = 刃先 − 刃元、v = 命中フレームの刃先速度、n = b × v。
    /// ローカル +Y = 刃元→標的中心を振りの面へ射影した向き、+Z = 面の法線、+X は振り抜く側。
    /// 位置 = 刃元、倍率 = 刃元→手前側表面（面へ射影）/ WhiteCore の外縁比。
    /// </summary>
    private static void HandleEffectPlayed(SwordHit hit, NormalSlashEffect playing)
    {
        _placements++;
        SwordSwing swing = hit.Swing;
        _lastPlacedRoot = swing.RootPosition;
        _lastPlacedTime = Time.time;
        _lastPlacedEffect = playing;
        string label = "effect#" + _placements;
        Vector3 blade = swing.BladeDirection;
        Vector3 velocity = swing.TipVelocity;
        Vector3 normal = Vector3.Cross(blade, velocity);
        if (normal.sqrMagnitude <= 0.000001f)
        {
            Check(false, label + ": 命中時の刃と刃先速度がある");
            return;
        }
        normal.Normalize();

        Vector3 expectedUp = Vector3.ProjectOnPlane(hit.TargetCenter - swing.RootPosition, normal);
        if (expectedUp.sqrMagnitude <= 0.000001f)
            expectedUp = Vector3.ProjectOnPlane(blade, normal);
        expectedUp.Normalize();
        float projectedSurface = Vector3.ProjectOnPlane(hit.NearSurfacePoint - swing.RootPosition, normal).magnitude;
        float expectedScale = Mathf.Max(0.1f, projectedSurface / NormalSlashEffect.WhiteCoreOuterRadiusRatio);

        Transform effect = playing.transform;
        float upDot = Vector3.Dot(effect.up, expectedUp);
        float rightDot = Vector3.Dot(effect.right, velocity.normalized);
        float normalDot = Mathf.Abs(Vector3.Dot(effect.forward, normal));
        float positionError = Vector3.Distance(effect.position, swing.RootPosition);
        float scaleError = Mathf.Abs(effect.lossyScale.x - expectedScale);

        Evidence.Add(string.Format(
            CultureInfo.InvariantCulture,
            "  {0} up·target={1:F3} right·v={2:F3} |forward·n|={3:F3} posErr={4:F4} scale={5:F3} expected={6:F3}",
            label,
            upDot,
            rightDot,
            normalDot,
            positionError,
            effect.lossyScale.x,
            expectedScale));
        Check(upDot > 0.99f, label + ": 弧のローカル+Y が刃元→標的の向き（振りの面上）");
        Check(rightDot > 0f, label + ": 弧のローカル+X が振り抜く側");
        Check(normalDot > 0.99f, label + ": 弧のローカル+Z が面の法線と一致");
        Check(positionError < 0.02f, label + ": 弧の位置が刃元");
        Check(scaleError < 0.02f, label + ": 弧の大きさが刃元→手前側表面の距離");
    }

    private static int BrightPixelCount(Texture2D texture)
    {
        Color32[] pixels = texture.GetPixels32();
        int bright = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            int value = pixels[i].r + pixels[i].g + pixels[i].b;
            if (value > 150)
                bright++;
        }
        return bright;
    }

    private static IEnumerator Wait(float seconds)
    {
        float end = Time.time + seconds;
        do
        {
            yield return null;
        }
        while (Time.time < end);
    }

    private static int TotalHits()
    {
        WeaponModuleTestTarget[] targets = _test.Targets;
        int total = 0;
        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i] != null)
                total += targets[i].HitCount;
        }
        return total;
    }

    private static bool NoTargetHitTwice()
    {
        WeaponModuleTestTarget[] targets = _test.Targets;
        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i] != null && targets[i].HitCount > 1)
                return false;
        }
        return true;
    }

    private static void Check(bool condition, string message)
    {
        Evidence.Add((condition ? "  [OK] " : "  [NG] ") + message);
        if (!condition)
            _failures++;
    }
}
