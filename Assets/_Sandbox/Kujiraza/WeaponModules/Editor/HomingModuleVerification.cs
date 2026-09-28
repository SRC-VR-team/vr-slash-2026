using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>接続中EditorのPlay Modeで本番のUpgrade/PlayerInput経路を検証する。</summary>
public static class HomingModuleVerification
{
    private static HomingModuleGameplayTestController _test;
    private static int _failures;
    private static string _detail;
    private static bool _touchStarted;
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static bool _originalRunInBackground;

    [MenuItem("Tools/Weapon Modules/Verify Homing (Play Mode)")]
    public static void Run()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Open HomingModuleGameplayTest and enter Play Mode first.");
        if (Steps.Count != 0)
            throw new InvalidOperationException("Homing verification is already running.");

        _test = Object.FindAnyObjectByType<HomingModuleGameplayTestController>();
        if (_test == null)
            throw new InvalidOperationException("Homing Sandbox controller is not loaded.");

        _failures = 0;
        _detail = "not completed";
        _originalRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        Steps.Push(Verify());
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Play Mode stopped during verification.");
            if (_touchStarted)
                Simulate(TouchPhase.Stationary);
            IEnumerator current = Steps.Peek();
            if (!current.MoveNext())
            {
                Steps.Pop();
                if (Steps.Count == 0) Finish();
            }
            else if (current.Current is IEnumerator nested)
            {
                Steps.Push(nested);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            _failures++;
            _detail = exception.Message;
            Finish();
        }
    }

    private static IEnumerator Verify()
    {
        var game = GameManager.Instance;
        var host = _test.Host;
        var gun = _test.Gun;
        Require(game != null && host != null && gun != null, "GameManager / WeaponModuleHost / GunWeapon refs");
        if (game.Phase == GamePhase.Title)
            game.RequestStartGame();
        _test.AlignRange();
        _test.ResetTargets();

        _test.ApplyHoming();
        yield return Wait(0.1f);
        HomingModule module = host.Modules.OfType<HomingModule>().SingleOrDefault();
        Require(module != null, "Homing UpgradeData attaches one HomingModule");
        if (module == null) yield break;

        var serialized = new SerializedObject(module);
        Require(Mathf.Abs(serialized.FindProperty("_shotsPerSecond").floatValue - 10f) < 0.001f,
            "default homing rate is 10/s");
        Require(Mathf.Abs(serialized.FindProperty("_damage").floatValue - 2f) < 0.001f,
            "default homing damage is 2");
        GameObject projectilePrefab = serialized.FindProperty("_projectilePrefab").objectReferenceValue as GameObject;
        Require(projectilePrefab != null
            && projectilePrefab.GetComponent<HomingProjectile>() != null
            && projectilePrefab.GetComponent<Collider>() == null,
            "homing projectile has no collider");

        int projectileCountBefore = CountProjectiles();
        Simulate(TouchPhase.Began);
        _touchStarted = true;
        yield return Wait(1f);
        Simulate(TouchPhase.Ended);
        _touchStarted = false;
        yield return Wait(0.4f);

        int projectileCountAfter = CountProjectiles();
        bool observedHomingDamage = _test.Targets.Any(t =>
            t != null && t.HasLastDamage && Mathf.Abs(t.LastDamage.Amount - 2f) < 0.01f);
        Require(projectileCountAfter > projectileCountBefore, "real PlayerInput fire creates pooled HomingProjectile instances");
        Require(observedHomingDamage, "a homing hit routes 2 damage through IDamageable");
        _detail = $"projectiles={projectileCountAfter}, homingDamageObserved={observedHomingDamage}";
    }

    private static IEnumerator Wait(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private static void Simulate(TouchPhase phase)
    {
        MethodInfo method = typeof(Input).GetMethod(
            "SimulateTouch",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null)
            throw new MissingMethodException("Input.SimulateTouch");
        method.Invoke(null, new object[]
        {
            new Touch { fingerId = 0, position = new Vector2(800, 400), phase = phase }
        });
    }

    private static int CountProjectiles() => Resources.FindObjectsOfTypeAll<HomingProjectile>()
        .Count(projectile => projectile != null && projectile.gameObject.scene.IsValid());

    private static void Require(bool condition, string label)
    {
        if (!condition)
        {
            _failures++;
            _detail = "failed: " + label + " | " + _test.Snapshot();
            Debug.LogError("[HomingVerification] " + _detail);
        }
        else
        {
            Debug.Log("[HomingVerification] PASS " + label);
        }
    }

    private static void Finish()
    {
        EditorApplication.update -= Tick;
        if (_touchStarted)
        {
            try { Simulate(TouchPhase.Ended); }
            catch (Exception exception) { Debug.LogWarning(exception.Message); }
        }
        _touchStarted = false;
        Application.runInBackground = _originalRunInBackground;
        string status = _failures == 0 ? "PASS" : "FAIL";
        int children = CountProjectiles();
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string resultDirectory = Path.Combine(projectRoot, "Temp", "AgentVerify", "results");
        Directory.CreateDirectory(resultDirectory);
        string result = "{\"name\":\"HomingModule\",\"status\":\"" + status
            + "\",\"failures\":" + _failures.ToString(CultureInfo.InvariantCulture)
            + ",\"children\":" + children.ToString(CultureInfo.InvariantCulture)
            + ",\"detail\":\"" + _detail.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", " ").Replace("\n", " ")
            + "\",\"finishedAt\":\"" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\"}";
        File.WriteAllText(Path.Combine(resultDirectory, "HomingModule.json"), result);
        Debug.Log($"[HomingVerification] {status} failures={_failures} children={children} detail={_detail}");
        Steps.Clear();
    }
}
