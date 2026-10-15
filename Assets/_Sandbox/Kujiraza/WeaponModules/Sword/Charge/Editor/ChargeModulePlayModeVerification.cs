using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class ChargeModulePlayModeVerification
{
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Evidence = new List<string>();
    private static SwordModuleGameplayTestController _test;
    private static ControllerRecordingPlayer _player;
    private static WeaponModuleTestTarget _target;
    private static ChargeModule _module;
    private static SwordSwingDetector _swingDetector;
    private static int _swingObservations;
    private static string _lastSwingDiagnostic = "none";
    private static float _previousCaptureDeltaTime;
    private static bool _previousRunInBackground;
    private static string _outputDirectory;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify Charge Module (Play Mode)")]
    public static void Run() => Run(Path.Combine(Path.GetTempPath(), "ChargeModuleVerification"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open the Charge module gameplay test scene and enter Play Mode first.");

        _test = Object.FindAnyObjectByType<SwordModuleGameplayTestController>();
        if (_test == null || _test.Player == null || _test.Sword == null)
            throw new InvalidOperationException("Charge module gameplay test is not loaded.");
        _player = _test.Player;
        _target = FindTarget();
        if (_target == null)
            throw new InvalidOperationException("Charge verification target is missing.");

        _previousCaptureDeltaTime = Time.captureDeltaTime;
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        Time.captureDeltaTime = 1f / Mathf.Max(1, _player.SampleRate);
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(outputDirectory);
        Evidence.Clear();
        Result = "Running";
        Steps.Push(Verify());
        EditorApplication.update += Tick;
    }

    private static WeaponModuleTestTarget FindTarget()
    {
        foreach (WeaponModuleTestTarget target in _test.Targets)
            if (target != null && target.BuildsCombo)
                return target;
        return null;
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

    private static IEnumerator Verify()
    {
        Require(GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage, "InStage");
        foreach (WeaponModuleTestTarget target in _test.Targets)
            if (target != null)
                target.gameObject.SetActive(target == _target);
        SetLayerRecursively(_target.transform, 6);

        _test.ApplyUpgrade();
        yield return NextFrame();
        _module = _test.Sword.GetComponentInChildren<ChargeModule>(true);
        Require(_module != null, "ChargeModule attached to Sword");
        Require(Object.FindAnyObjectByType<GunWeapon>()?.GetComponentInChildren<ChargeModule>(true) == null,
            "ChargeModule absent from Gun");
        Transform playerRig = (Transform)typeof(ChargeModule)
            .GetField("_playerRig", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(_module);
        _swingDetector = (SwordSwingDetector)typeof(SwordWeapon)
            .GetField("_swingDetector", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(_test.Sword);
        Require(_swingDetector != null, "SwordSwingDetector assigned");
        _swingDetector.OnSwingStarted += ObserveSwing;

        SetField(_module, "_maximumChargeSeconds", 10f);
        _target.ResetTarget();
        _swingObservations = 0;
        _player.SetChargeHeldForSandbox(true);
        _player.PlaySegment(RecordingSegmentKind.Swing, 3);
        yield return WaitForHit(20, "stage 1 projectile hit");
        Require(_swingObservations > 0, "Sword swing-start observed");
        Require(_target.HasLastDamage && Mathf.Approximately(_target.LastDamage.Amount, 40f), "stage 1 damage is 40");
        Require(_target.LastDamage.Type == DamageType.Sword, "stage 1 damage type is Sword");
        Record($"stage1 damage={_target.LastDamage.Amount} type={_target.LastDamage.Type} hits={_target.HitCount}");

        SetField(_module, "_maximumChargeSeconds", 2f);
        _target.ResetTarget();
        _swingObservations = 0;
        _player.PlaySegment(RecordingSegmentKind.Swing, 3);
        yield return WaitForHit(20, "stage 2 projectile hit");
        Require(_swingObservations > 0, "Sword swing-start observed for stage 2");
        Require(_target.HasLastDamage && Mathf.Approximately(_target.LastDamage.Amount, 80f), "stage 2 damage is 80");
        Require(_target.LastDamage.Type == DamageType.Sword, "stage 2 damage type is Sword");
        Record($"stage2 damage={_target.LastDamage.Amount} type={_target.LastDamage.Type} hits={_target.HitCount}");

        _player.SetChargeHeldForSandbox(false);
        _player.Release();
        Record($"phase={GameManager.Instance.Phase} module=ChargeModule targetHp={_target.Hp} hits={_target.HitCount} runtimeProjectiles={Object.FindObjectsByType<ChargeSlashProjectile>(FindObjectsSortMode.None).Length}");
    }

    private static IEnumerator WaitForHit(int seconds, string label)
    {
        int frames = 0;
        while (_target.HitCount == 0)
        {
            yield return NextFrame();
            Require(++frames < _player.SampleRate * seconds, label + " timeout");
        }
    }

    private static IEnumerator NextFrame()
    {
        int frame = Time.frameCount;
        while (Time.frameCount == frame)
            yield return null;
    }

    private static void SetField(ChargeModule module, string name, float value)
    {
        typeof(ChargeModule).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(module, value);
    }

    private static void ObserveSwing(SwordSwing swing)
    {
        _swingObservations++;
        Transform playerRig = (Transform)typeof(ChargeModule)
            .GetField("_playerRig", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(_module);
        _target.transform.position = swing.RootPosition + playerRig.forward * 4f;
        Physics.SyncTransforms();

        bool sphereCastHit = Physics.SphereCast(
            swing.RootPosition,
            1f,
            playerRig.forward,
            out RaycastHit hit,
            20f,
            1 << 6,
            QueryTriggerInteraction.Collide);
        int projectiles = Object.FindObjectsByType<ChargeSlashProjectile>(FindObjectsSortMode.None).Length;
        _lastSwingDiagnostic =
            $"root={swing.RootPosition:F2} forward={playerRig.forward:F2} charge={_module.ChargeSeconds:F2}s "
            + $"stage={_module.ChargeStage} projectiles={projectiles} sphereCastHit={sphereCastHit} "
            + $"hit={(sphereCastHit && hit.collider != null ? hit.collider.name : "none")} target={_target.transform.position:F2}";
        Record($"swing-start {_swingObservations} {_lastSwingDiagnostic}");
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        foreach (Transform child in root)
            SetLayerRecursively(child, layer);
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
        {
            string charge = _module != null
                ? $" charge={_module.ChargeSeconds:F2}s/stage{_module.ChargeStage}"
                : string.Empty;
            int projectiles = Object.FindObjectsByType<ChargeSlashProjectile>(FindObjectsSortMode.None).Length;
            throw new InvalidOperationException(
                label + charge + $" projectiles={projectiles} swingStarts={_swingObservations} "
                + $"lastSwing={_lastSwingDiagnostic} target={_target.transform.position:F2} | " + _test.Snapshot());
        }
    }

    private static void Record(string line)
    {
        Evidence.Add(line);
        Debug.Log("[ChargeModuleVerification] " + line);
    }

    private static void Finish(string result)
    {
        EditorApplication.update -= Tick;
        Steps.Clear();
        if (_swingDetector != null)
            _swingDetector.OnSwingStarted -= ObserveSwing;
        _player?.SetChargeHeldForSandbox(false);
        _player?.Release();
        Time.captureDeltaTime = _previousCaptureDeltaTime;
        Application.runInBackground = _previousRunInBackground;
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[ChargeModuleVerification] " + result);
    }
}
