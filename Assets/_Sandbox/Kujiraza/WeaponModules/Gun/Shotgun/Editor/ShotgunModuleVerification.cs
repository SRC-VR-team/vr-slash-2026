using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class ShotgunModuleVerification
{
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<Object> Temporary = new List<Object>();
    private static readonly List<string> Evidence = new List<string>();
    private static ShotgunModuleGameplayTestController _test;
    private static GunWeapon _gun;
    private static WeaponModuleHost _host;
    private static Transform _muzzle;
    private static Transform _rangeRoot;
    private static ShotgunVerificationTarget _target;
    private static ShotgunHitProbe _probe;
    private static ShotgunModule _shotgun;
    private static ShotgunSpreadVisualization _spreadVisualization;
    private static int _comboBefore;
    private static string _outputDirectory;
    private static bool _rangeRootWasActive;
    private static bool _useFixedSeedForVerification;
    private static int _verificationSeed;
    private static UnityEngine.Random.State _randomState;
    private static readonly MethodInfo SimulateTouch = typeof(Input).GetMethod(
        "SimulateTouch",
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

    public static string Result { get; private set; } = "Not run";

    [InitializeOnLoadMethod]
    private static void RegisterPlayModeCleanup()
    {
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
    }

    private static void HandlePlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode)
            ClearLegacySpreadPreview();
    }

    [MenuItem("Tools/Weapon Modules/Verify Shotgun (Play Mode)")]
    public static void Run() => Run(Path.Combine(Path.GetTempPath(), "ShotgunModuleVerification"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open ShotgunModuleGameplayTest and enter Play Mode first.");

        _test = Object.FindAnyObjectByType<ShotgunModuleGameplayTestController>();
        if (_test == null)
            throw new InvalidOperationException("Shotgun Sandbox is not loaded.");

        _gun = _test.Gun;
        _host = _test.Host;
        _muzzle = _test.Muzzle;
        _rangeRoot = _test.RangeRoot;
        _spreadVisualization = Object.FindAnyObjectByType<ShotgunSpreadVisualization>();
        _useFixedSeedForVerification = _test.UseFixedSeedForVerification;
        _verificationSeed = _test.VerificationSeed;
        if (_gun == null || _host == null || _muzzle == null || _rangeRoot == null
            || _spreadVisualization == null)
            throw new InvalidOperationException("Shotgun Sandbox references are incomplete.");
        if (SimulateTouch == null)
            throw new InvalidOperationException("Unity Legacy Input SimulateTouch is unavailable.");

        ClearLegacySpreadPreview();
        _spreadVisualization.ClearActualImpacts();
        _rangeRootWasActive = _rangeRoot.gameObject.activeSelf;
        _randomState = UnityEngine.Random.state;
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(outputDirectory);
        Evidence.Clear();
        Result = "Running";
        Evidence.Add(_useFixedSeedForVerification
            ? $"verification random mode=fixed seed={_verificationSeed}"
            : "verification random mode=unseeded");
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
            Finish("FAIL: " + exception);
        }
    }

    private static void Finish(string result)
    {
        EditorApplication.update -= Tick;
        Steps.Clear();
        Touch(TouchPhase.Ended);
        if (_gun != null)
            _gun.enabled = true;
        if (result.StartsWith("FAIL:", StringComparison.Ordinal)
            && EditorApplication.isPlaying && _test != null && GameManager.Instance != null)
        {
            if (GameManager.Instance.Phase == GamePhase.InStage)
                _test.ReturnToTitle();
            if (GameManager.Instance.Phase == GamePhase.Title)
                GameManager.Instance.RequestStartGame();
        }
        if (_rangeRoot != null)
            _rangeRoot.gameObject.SetActive(_rangeRootWasActive);
        UnityEngine.Random.state = _randomState;
        foreach (Object item in Temporary)
        {
            if (item != null)
                Object.Destroy(item);
        }
        Temporary.Clear();
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[ShotgunVerification] " + result);
    }

    private static IEnumerator Wait(float seconds)
    {
        float end = Time.time + seconds;
        do { yield return null; } while (Time.time < end);
    }

    private static void Touch(TouchPhase phase)
    {
        if (phase == TouchPhase.Began && _useFixedSeedForVerification)
            UnityEngine.Random.InitState(_verificationSeed);

        SimulateTouch.Invoke(null, new object[]
        {
            new Touch
            {
                fingerId = 0,
                position = new Vector2(800, 400),
                phase = phase,
            }
        });
    }

    private static IEnumerator Fire(float hold = 0.05f, float settle = 0.3f)
    {
        Touch(TouchPhase.Began);
        yield return Wait(hold);
        Touch(TouchPhase.Ended);
        yield return Wait(settle);
    }

    private static IEnumerator FireAndObserveE9()
    {
        Touch(TouchPhase.Began);
        yield return Wait(0.05f);
        Touch(TouchPhase.Ended);
        yield return Wait(0.03f);
        ShotgunMuzzleEffect[] effects = Resources.FindObjectsOfTypeAll<ShotgunMuzzleEffect>()
            .Where(effect => effect != null && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
            .ToArray();
        Require(effects.Length == 1 && effects[0].IsPlaying && effects[0].gameObject.activeSelf,
            "one E-9 effect plays for a shotgun shot");
        Require(Vector3.Distance(effects[0].transform.position, _muzzle.position) < 0.001f
            && Quaternion.Angle(effects[0].transform.rotation, _muzzle.rotation) < 0.1f,
            "E-9 is positioned and oriented at the muzzle");
        yield return Wait(0.3f);
        Require(!effects[0].IsPlaying && !effects[0].gameObject.activeSelf,
            "E-9 hides itself after natural completion");
    }

    private static ShotgunMuzzleEffect[] GetRuntimeE9Effects()
    {
        return Resources.FindObjectsOfTypeAll<ShotgunMuzzleEffect>()
            .Where(effect => effect != null && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
            .ToArray();
    }

    private static GunLaserEffect[] GetRuntimeE7Effects()
    {
        return Resources.FindObjectsOfTypeAll<GunLaserEffect>()
            .Where(effect => effect != null && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
            .ToArray();
    }

    private static IEnumerator VerifyE9RetriggerAndDisable()
    {
        Touch(TouchPhase.Began);
        yield return Wait(0.02f);
        Touch(TouchPhase.Ended);
        yield return Wait(0.08f);

        ShotgunMuzzleEffect[] effects = GetRuntimeE9Effects();
        Require(effects.Length == 1 && effects[0].IsPlaying,
            "E-9 is still playing before the retrigger");
        ShotgunMuzzleEffect effect = effects[0];

        Touch(TouchPhase.Began);
        yield return Wait(0.02f);
        Touch(TouchPhase.Ended);
        yield return Wait(0.1f);
        effects = GetRuntimeE9Effects();
        Require(effects.Length == 1 && effects[0] == effect
            && effect.IsPlaying && effect.gameObject.activeSelf,
            "rapid retrigger restarts the same E-9 instance before completion");
        Record("rapid E-9 retrigger reuses one instance");
        yield return Wait(0.12f);
        Require(!effect.IsPlaying && !effect.gameObject.activeSelf,
            "retriggered E-9 also completes naturally");

        Touch(TouchPhase.Began);
        yield return Wait(0.03f);
        ShotgunMuzzleEffect[] beforeDisable = GetRuntimeE9Effects();
        Require(beforeDisable.Length == 1 && beforeDisable[0].IsPlaying,
            "E-9 is active before GunWeapon is disabled");
        Touch(TouchPhase.Ended);
        _gun.enabled = false;
        yield return Wait(0.05f);
        Require(GetRuntimeE9Effects().Length == 0,
            "disabling GunWeapon destroys its E-9 instance");

        _gun.enabled = true;
        yield return null;
        Touch(TouchPhase.Began);
        yield return Wait(0.03f);
        Touch(TouchPhase.Ended);
        ShotgunMuzzleEffect[] afterEnable = GetRuntimeE9Effects();
        Require(afterEnable.Length == 1 && afterEnable[0].IsPlaying,
            "GunWeapon re-enable creates one playable E-9 instance");
        Require(afterEnable[0].GetComponentsInChildren<Renderer>(true).Length == 4,
            "E-9 re-enable does not accumulate layers");
        yield return Wait(0.3f);
        Require(!afterEnable[0].IsPlaying && !afterEnable[0].gameObject.activeSelf,
            "re-enabled E-9 completes and hides");
        Record("E-9 disable/re-enable cleanup");
    }

    private static void Reset()
    {
        _target.ResetTarget();
        _probe.ResetTracking();
        _comboBefore = GameManager.Instance.Combo;
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException(label + " | " + _test.Snapshot());
    }

    private static void Check(
        string label,
        int expectedHits,
        float expectedDamage,
        int expectedCombo,
        int expectedOnHitCount)
    {
        Require(_target.HitCount == expectedHits, label + " target hit count");
        Require(Mathf.Abs(_target.DamageSum - expectedDamage) < 0.01f, label + " target damage");
        Require(GameManager.Instance.Combo - _comboBefore == expectedCombo, label + " combo count");
        Require(_probe.HitCount == expectedOnHitCount, label + " OnHit count");
        Require(Mathf.Abs(_probe.DamageSum - expectedDamage) < 0.01f, label + " OnHit damage");
        Record(label);
    }

    private static void Record(string label)
    {
        string line = label + " " + _test.Snapshot()
            + $" probeHits={_probe.HitCount} probeDamage={_probe.DamageSum:0.##}";
        Evidence.Add(line);
        Debug.Log("[ShotgunVerification] " + line);
    }

    private static ShotgunVerificationTarget CreateTarget(string name, Vector3 position, float diameter)
    {
        GameObject targetObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Temporary.Add(targetObject);
        targetObject.name = name;
        targetObject.layer = LayerMask.NameToLayer("Damageable");
        targetObject.transform.position = position;
        targetObject.transform.localScale = Vector3.one * diameter;
        return targetObject.AddComponent<ShotgunVerificationTarget>();
    }

    private static ShotgunVerificationTarget CreateSpreadCaptureBoard(float distance)
    {
        GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Temporary.Add(board);
        board.name = "Shotgun Spread Capture Board";
        board.layer = LayerMask.NameToLayer("Damageable");
        board.transform.SetPositionAndRotation(
            _muzzle.position + _muzzle.forward * distance,
            _muzzle.rotation);
        board.transform.localScale = new Vector3(1.4f, 1.4f, 0.02f);
        return board.AddComponent<ShotgunVerificationTarget>();
    }

    private static void ClearLegacySpreadPreview()
    {
        DestroyPreviewRoot("Spread Projection Board");
        DestroyPreviewRoot("Spread Backboard (1.4m)");
        DestroyPreviewRoot("Spread Chart");
    }

    private static void DestroyPreviewRoot(string childName)
    {
        GameObject child = GameObject.Find(childName);
        while (child != null && child.transform.root.name == "Shotgun Spread Preview")
        {
            Object.DestroyImmediate(child.transform.root.gameObject);
            child = GameObject.Find(childName);
        }
    }

    [MenuItem("Tools/Weapon Modules/Build Shotgun 3D Visualization")]
    public static void BuildSpreadVisualization()
    {
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("Stop Play Mode before rebuilding the scene visualization.");

        ShotgunSpreadVisualization visualizer = Object.FindAnyObjectByType<ShotgunSpreadVisualization>();
        if (visualizer == null)
            throw new InvalidOperationException("Shotgun 3D visualization object is not in the active scene.");

        const string materialPath = "Assets/_Sandbox/Kujiraza/WeaponModules/Gun/Shotgun/ShotgunSpreadGuide.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            throw new InvalidOperationException("No supported unlit shader was found.");
        if (material == null)
        {
            material = new Material(shader)
            {
                name = "Shotgun Spread Guide",
                color = Color.white,
            };
            AssetDatabase.CreateAsset(material, materialPath);
            AssetDatabase.SaveAssets();
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
        }

        Undo.RecordObject(visualizer, "Build shotgun 3D visualization");
        visualizer.CreateSceneGeometry(material);
        EditorUtility.SetDirty(visualizer);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(visualizer.gameObject.scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(visualizer.gameObject.scene);
    }

    private static IEnumerator Verify()
    {
        Touch(TouchPhase.Ended);
        _rangeRoot.gameObject.SetActive(false);
        _target = CreateTarget(
            "Shotgun Verification Target",
            _muzzle.position + _muzzle.forward * 4f,
            2.2f);
        Physics.SyncTransforms();

        GameObject probePrefab = new GameObject("Shotgun verification probe prefab");
        Temporary.Add(probePrefab);
        probePrefab.SetActive(false);
        probePrefab.AddComponent<ShotgunHitProbe>();
        UpgradeData probeData = ScriptableObject.CreateInstance<UpgradeData>();
        Temporary.Add(probeData);
        probeData.target = WeaponKind.Gun;
        probeData.socketName = "muzzle";
        probeData.modulePrefab = probePrefab;
        GameManager.Instance.RequestUpgrade(probeData);
        _probe = _host.Modules.OfType<ShotgunHitProbe>().Single();

        Reset();
        yield return Fire();
        Check("modified damage / no-module fallback", 1, 15f, 1, 1);
        Require(Resources.FindObjectsOfTypeAll<GunMuzzleEffect>().Count(
            effect => effect != null && effect.gameObject.hideFlags == HideFlags.HideAndDontSave) == 1,
            "fallback uses one E-8 effect instance");

        UpgradeCatalog catalog = AssetDatabase.LoadAssetAtPath<UpgradeCatalog>(
            "Assets/_Project/Data/Upgrades/Catalogs.asset");
        Require(catalog != null && catalog.all.Contains(_test.ShotgunUpgrade), "Shotgun.asset is in the catalog");
        _test.ApplyShotgun();
        _shotgun = _host.Modules.OfType<ShotgunModule>().Single();
        Require(_shotgun.transform.parent == _muzzle
            && _shotgun.transform.localPosition == Vector3.zero
            && _shotgun.transform.localRotation == Quaternion.identity,
            "module is mounted at the muzzle socket");
        SerializedObject shotgunSettings = new SerializedObject(_shotgun);
        Require(shotgunSettings.FindProperty("_pelletCount").intValue == 8, "default pellet count");
        Require(Mathf.Abs(shotgunSettings.FindProperty("_spreadAngle").floatValue - 15f) < 0.001f,
            "default cone opening angle");
        Require(Mathf.Abs(shotgunSettings.FindProperty("_damage").floatValue - 15f) < 0.001f,
            "default pellet damage");
        Require(shotgunSettings.FindProperty("_fireInterval").floatValue == 0f
            && shotgunSettings.FindProperty("_range").floatValue == 0f,
            "default fire interval and range use the gun settings");

        Reset();
        yield return FireAndObserveE9();
        Check("eight pellets / per-pellet damage, combo, and OnHit", 8, 160f, 8, 8);
        yield return ShotgunTracerVerification.Verify(_test, _target, _probe, Record);
        Require(Resources.FindObjectsOfTypeAll<ShotgunMuzzleEffect>().Count(
            effect => effect != null && effect.gameObject.hideFlags == HideFlags.HideAndDontSave) == 1,
            "shotgun uses one E-9 effect instance");
        Require(Resources.FindObjectsOfTypeAll<GunMuzzleEffect>().Where(
            effect => effect != null && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
            .All(effect => !effect.IsPlaying),
            "shotgun fire stops the E-8 effect");

        _test.ApplyShotgun();
        Require(_host.Modules.OfType<ShotgunModule>().Count() == 1
            && _host.Modules.OfType<ShotgunModule>().Single() == _shotgun,
            "duplicate acquisition keeps one module instance");
        Reset();
        yield return Fire();
        Check("duplicate acquisition has no stack effect", 8, 160f, 8, 8);

        _target.transform.position = _muzzle.position + _muzzle.forward * 4f;
        ShotgunVerificationTarget blocker = CreateTarget(
            "Spread Foreground Target",
            _muzzle.position + _muzzle.forward * 2f,
            2.2f);
        Physics.SyncTransforms();
        Reset();
        yield return Fire();
        Require(blocker.HitCount == 8 && Mathf.Abs(blocker.DamageSum - 160f) < 0.01f,
            "foreground target receives every pellet");
        Require(_target.HitCount == 0 && Mathf.Abs(_target.DamageSum) < 0.01f,
            "pellets do not hit targets behind the foreground target");
        Require(GameManager.Instance.Combo - _comboBefore == 8,
            "foreground hits add one combo per pellet");
        Require(_probe.HitCount == 8 && Mathf.Abs(_probe.DamageSum - 160f) < 0.01f,
            "foreground hits invoke OnHit once per pellet");
        Record("spread pellets do not penetrate foreground targets");
        blocker.gameObject.SetActive(false);

        _target.gameObject.SetActive(false);
        Vector3 right = _muzzle.right;
        Vector3 forward = _muzzle.forward;
        Vector3 center = _muzzle.position + forward * 5f;
        var distributionTargets = new[]
        {
            CreateTarget("Spread Center", center, 0.4f),
            CreateTarget("Spread Right", center + right * 0.42f, 0.4f),
            CreateTarget("Spread Left", center - right * 0.42f, 0.4f),
            CreateTarget("Spread Up", center + _muzzle.up * 0.42f, 0.4f),
            CreateTarget("Spread Down", center - _muzzle.up * 0.42f, 0.4f),
            CreateTarget("Outside 15 Degree Cone", center + right * 0.9f, 0.16f),
        };
        Physics.SyncTransforms();
        int[] firstDistribution;
        int distributionShots = _useFixedSeedForVerification ? 1 : 3;
        Reset();
        for (int shot = 0; shot < distributionShots; shot++)
            yield return Fire();
        firstDistribution = distributionTargets.Select(target => target.HitCount).ToArray();
        Require(firstDistribution.Sum() > 0 && firstDistribution.Sum() <= 8 * distributionShots,
            "random spread produces at most one hit per pellet");
        Require(firstDistribution.Take(5).Count(hits => hits > 0) >= 2,
            "spread reaches multiple distinct targets inside the 15-degree cone");
        int distributionHitCount = firstDistribution.Sum();
        Require(GameManager.Instance.Combo - _comboBefore == distributionHitCount,
            "spread distribution combo equals the number of pellet hits");
        Require(_probe.HitCount == distributionHitCount
            && Mathf.Abs(_probe.DamageSum - distributionHitCount * 20f) < 0.01f,
            "spread distribution OnHit count and damage match its pellet hits");
        Require(firstDistribution[5] == 0, "target outside the 15-degree cone is untouched");
        Record((_useFixedSeedForVerification ? "fixed-seed" : "unseeded three-shot")
            + " spread distribution " + string.Join(",", firstDistribution));

        if (_useFixedSeedForVerification)
        {
            foreach (ShotgunVerificationTarget target in distributionTargets)
                target.ResetTarget();
            _probe.ResetTracking();
            _comboBefore = GameManager.Instance.Combo;
            yield return Fire();
            int[] repeatedDistribution = distributionTargets.Select(target => target.HitCount).ToArray();
            Require(firstDistribution.SequenceEqual(repeatedDistribution), "fixed seed repeats the same spread");
            Record("fixed-seed repeat " + string.Join(",", repeatedDistribution));
        }

        foreach (ShotgunVerificationTarget target in distributionTargets)
            target.gameObject.SetActive(false);
        ShotgunVerificationTarget captureBoard = CreateSpreadCaptureBoard(4f);
        Physics.SyncTransforms();
        Reset();
        yield return Fire();
        Require(captureBoard.HitCount == 8
            && Mathf.Abs(captureBoard.DamageSum - 160f) < 0.01f
            && captureBoard.HitPoints.Count == 8,
            "spread preview captures all eight actual pellet impact points on the backboard");
        Require(GameManager.Instance.Combo - _comboBefore == 8
            && _probe.HitCount == 8
            && Mathf.Abs(_probe.DamageSum - 160f) < 0.01f,
            "spread preview shot keeps per-pellet combo and OnHit behavior");
        _spreadVisualization.ShowActualImpacts(captureBoard.HitPoints);
        Record("3D spread visualization: eight actual pellet traces and impact points");
        captureBoard.gameObject.SetActive(false);

        _target.gameObject.SetActive(true);
        _target.transform.position = _muzzle.position + forward * 2.5f;
        shotgunSettings.Update();
        shotgunSettings.FindProperty("_range").floatValue = 3f;
        shotgunSettings.ApplyModifiedPropertiesWithoutUndo();
        Physics.SyncTransforms();
        Reset();
        yield return Fire();
        Check("custom range includes target within 3m", 8, 160f, 8, 8);

        _target.transform.position = _muzzle.position + forward * 4.5f;
        Physics.SyncTransforms();
        Reset();
        yield return Fire();
        Check("custom range excludes target beyond 3m", 0, 0f, 0, 0);

        shotgunSettings.Update();
        shotgunSettings.FindProperty("_range").floatValue = 0f;
        shotgunSettings.FindProperty("_fireInterval").floatValue = 0.5f;
        shotgunSettings.ApplyModifiedPropertiesWithoutUndo();
        _target.transform.position = _muzzle.position + forward * 4f;
        Physics.SyncTransforms();
        Reset();
        yield return Fire(1.1f, 0.3f);
        int rounds = _target.HitCount / 8;
        Require(_target.HitCount % 8 == 0, "continuous fire hits complete eight-pellet shots");
        Require(rounds == 3, "custom fire interval fires at 0.0, 0.5, and 1.0 seconds");
        Check("custom 0.5s fire interval / three shots", 24, 480f, 24, 24);

        GameObject[] effects = Resources.FindObjectsOfTypeAll<ShotgunMuzzleEffect>()
            .Where(effect => effect != null && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
            .Select(effect => effect.gameObject)
            .ToArray();
        Require(effects.Length == 1, "repeated fire reuses one E-9 object");
        Require(effects[0].GetComponentsInChildren<Renderer>(true).Length == 4,
            "repeated fire does not grow E-9 layers");
        Record("reused E-9 object and four layers");

        shotgunSettings.Update();
        shotgunSettings.FindProperty("_fireInterval").floatValue = 0.05f;
        shotgunSettings.ApplyModifiedPropertiesWithoutUndo();
        Reset();
        yield return VerifyE9RetriggerAndDisable();

        shotgunSettings.Update();
        shotgunSettings.FindProperty("_fireInterval").floatValue = 0f;
        shotgunSettings.ApplyModifiedPropertiesWithoutUndo();

        UpgradeData laserUpgrade = AssetDatabase.LoadAssetAtPath<UpgradeData>(
            "Assets/_Project/Data/Upgrades/Laser.asset");
        Require(laserUpgrade != null && catalog.all.Contains(laserUpgrade),
            "Laser.asset is in the catalog");
        GameManager.Instance.RequestUpgrade(laserUpgrade);
        Require(_host.Modules.OfType<ShotgunModule>().Single() == _shotgun
            && _host.Modules.OfType<LaserModule>().Count() == 1,
            "Laser and shotgun coexist as independent modules");
        _target.transform.position = _muzzle.position + forward * 4f;
        _target.transform.localScale = Vector3.one * 3f;
        Physics.SyncTransforms();
        Reset();
        Touch(TouchPhase.Began);
        yield return Wait(0.05f);
        ShotgunMuzzleEffect[] shotgunEffects = GetRuntimeE9Effects();
        GunLaserEffect[] laserEffects = GetRuntimeE7Effects();
        Require(shotgunEffects.Length == 1 && shotgunEffects[0].IsPlaying
            && laserEffects.Length == 1 && laserEffects[0].IsPlaying,
            "E-9 and E-7 play independently on the same combined shot");
        Require(Resources.FindObjectsOfTypeAll<ShotgunTracerEffect>().Count(
            effect => effect != null && effect.IsPlaying) == 8,
            "#210 shotgun traces coexist with the laser");
        Touch(TouchPhase.Ended);
        yield return Wait(0.3f);
        Require(_target.HitCount == 9 && Mathf.Abs(_target.DamageSum - 190f) < 0.01f,
            "combined shotgun and laser apply eight pellets plus one laser hit, without a basic shot");
        Require(GameManager.Instance.Combo - _comboBefore == 9,
            "combined shotgun and laser add one combo for each of nine hits");
        Require(_probe.HitCount == 9 && Mathf.Abs(_probe.DamageSum - 190f) < 0.01f,
            $"combined shot invokes OnHit for all hits; probeHits={_probe.HitCount} probeDamage={_probe.DamageSum:0.##}");
        Require(GetRuntimeE9Effects().Length == 1 && GetRuntimeE7Effects().Length == 1,
            "combined shot does not grow muzzle-effect instances");
        Record("shotgun + laser " + _test.Snapshot());

        Touch(TouchPhase.Began);
        yield return Wait(0.03f);
        Require(Resources.FindObjectsOfTypeAll<ShotgunTracerEffect>().Any(
            effect => effect != null && effect.IsPlaying), "#210 traces are playing before phase change");
        _test.ReturnToTitle();
        Touch(TouchPhase.Ended);
        Require(Resources.FindObjectsOfTypeAll<ShotgunTracerEffect>().All(
            effect => effect == null || !effect.IsPlaying), "#210 phase change immediately stops traces");
        Require(_host.Modules.Count == 0, "Title transition clears installed modules");
        GameManager.Instance.RequestStartGame();
        yield return Wait(0.05f);
        Require(GameManager.Instance.Phase == GamePhase.InStage && _host.Modules.Count == 0,
            "return to InStage starts clean for a repeatable run");
        Record("scene reset is repeatable");
    }
}

[CustomEditor(typeof(ShotgunModuleGameplayTestController))]
public sealed class ShotgunModuleGameplayTestControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "散弾コーンと8本の基準方向はScene Viewに常時表示されます。Play Mode検証後は実際の弾道と着弾点を3D表示します。",
            MessageType.Info);
        using (new EditorGUI.DisabledScope(
            !EditorApplication.isPlaying || ShotgunModuleVerification.Result == "Running"))
        {
            if (GUILayout.Button("Run #168 Completion Verification"))
                ShotgunModuleVerification.Run();
        }
        EditorGUILayout.LabelField("Last result", ShotgunModuleVerification.Result);
        if (ShotgunModuleVerification.Result == "Running")
            Repaint();
    }
}
