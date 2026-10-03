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
/// 振っている最中のフレームを RenderTexture に描いて PNG に残す。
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
            "axis note: Tip.forward = 剣ローカル -Z（刃の幅＝切れ味の出る向き）。"
            + "両方向とも振りとして数える（B2）。速度は船（MotionReference）に対する相対速度（A1）。");

        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Vertical, true);
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Horizontal, true);
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Diagonal, true);
        yield return MeasurePattern(SwordSwingTestDriver.SwingPattern.Reverse, true);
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
            yield return CaptureSwingFrame(pattern.ToString(), false);
        }

        yield return Wait(1.2f);

        int hits = TotalHits();
        Evidence.Add("  after: " + _test.BuildReport().Replace('\n', ' '));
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

    /// <summary>振っている最中のフレームを1枚撮る。その瞬間に合わせて姿勢の確認もする。</summary>
    private static IEnumerator CaptureSwingFrame(string label, bool checkEffectFollowsShip)
    {
        float startedAt = Time.time;
        while (Time.time - startedAt < 0.1f)
            yield return null;

        float previousScale = Time.timeScale;
        Time.timeScale = 0f;
        // 船が動いているときは、置いた場所から離れているのが正しいので位置の判定は別で行う。
        CheckEffectAlignment(label, checkEffectFollowsShip);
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
        _test.SwingNow();
        float deadline = Time.time + 2.5f;
        while (_test.SwingStartCount == 0 && Time.time < deadline)
            yield return null;
        bool started = _test.SwingStartCount > 0;
        Check(started, "移動中でも速く振れば検出する");
        if (started)
            yield return CaptureSwingFrame("moving", true);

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
        NormalSlashEffect playing = FindPlayingEffect();
        if (playing == null)
        {
            Check(false, "船の移動中: 再生中のエフェクトがある");
            return;
        }

        SwordSwing swing = _test.LastSwing;
        Transform effect = playing.transform;
        float movedWithShip = Vector3.Distance(effect.position, swing.RootPosition);
        float distanceFromBlade = Vector3.Distance(effect.position, _test.BladeRoot.position);
        float expectedTravel = Mathf.Abs(_test.ShipSpeed) * 0.1f;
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
    /// 再生中のエフェクトが設計どおりの姿勢で置かれているかを数値で確かめる。
    /// 見た目の良し悪しは人が見るしかないが、「弧の +Y = 刃の向き」「+X = 振り抜く向き」
    /// 「位置 = 刃元」「大きさ = 刃の長さ」はここで判定できる。
    /// 比べる相手は「振り始めの刃」なので、いまの刃ではなく SwordSwing を使う
    /// （エフェクトは振り始めの姿勢で1回だけ置かれ、そのあと刃だけが進む）。
    /// </summary>
    private static void CheckEffectAlignment(string label, bool skipPositionCheck = false)
    {
        SwordSwing swing = _test.LastSwing;
        Vector3 blade = swing.BladeDirection;
        float bladeLength = blade.magnitude;
        if (bladeLength <= 0.0001f || swing.TipVelocity.sqrMagnitude <= 0.0001f)
        {
            Check(false, label + ": 振り始めの刃と刃先速度がある");
            return;
        }

        NormalSlashEffect playing = FindPlayingEffect();
        if (playing == null)
        {
            Check(false, label + ": 再生中のエフェクトがある");
            return;
        }

        Vector3 bladeDirection = blade.normalized;
        Vector3 velocityDirection = swing.TipVelocity.normalized;
        Vector3 expectedNormal = Vector3.Cross(bladeDirection, velocityDirection).normalized;
        Transform effect = playing.transform;
        float upDot = Vector3.Dot(effect.up, bladeDirection);
        float rightDot = Vector3.Dot(effect.right, velocityDirection);
        float normalDot = Mathf.Abs(Vector3.Dot(effect.forward, expectedNormal));
        float positionError = Vector3.Distance(effect.position, swing.RootPosition);
        float scaleError = Mathf.Abs(effect.localScale.x - bladeLength);

        Evidence.Add(string.Format(
            CultureInfo.InvariantCulture,
            "  effect up·b={0:F3} right·v={1:F3} |forward·n|={2:F3} posErr={3:F4} scaleErr={4:F4}",
            upDot,
            rightDot,
            normalDot,
            positionError,
            scaleError));
        Check(upDot > 0.99f, label + ": 弧のローカル+Y が刃の向きと一致");
        Check(rightDot > 0.99f, label + ": 弧のローカル+X が振り抜く向きと一致");
        Check(normalDot > 0.99f, label + ": 弧のローカル+Z が面の法線と一致");
        if (!skipPositionCheck)
            Check(positionError < 0.02f, label + ": 弧の位置が刃元");
        Check(scaleError < 0.02f, label + ": 弧の大きさが刃の長さ");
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

    private static NormalSlashEffect FindPlayingEffect()
    {
        NormalSlashEffect[] instances = Object.FindObjectsByType<NormalSlashEffect>();
        for (int i = 0; i < instances.Length; i++)
        {
            if (instances[i] != null && instances[i].IsPlaying)
                return instances[i];
        }
        return null;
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
