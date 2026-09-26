using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>接続中EditorのPlay Modeで本番の入力/装着経路を検証。Quest入力の代用ではない。</summary>
public static class ExplosionModuleVerification
{
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<Object> Temporary = new List<Object>();
    private static readonly List<string> Evidence = new List<string>();
    private static ExplosionModuleGameplayTestController _test;
    private static GunWeapon _gun;
    private static WeaponModuleHost _host;
    private static Transform _muzzle;
    private static ExplosionHitProbe _probe;
    private static int _comboBefore;
    private static string _outputDirectory;
    private static float _originalFireRate;
    private static Quaternion _originalMuzzleRotation;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify Explosion (Play Mode)")]
    public static void Run() => Run(Path.Combine(Path.GetTempPath(), "ExplosionModuleVerification"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open ExplosionModuleGameplayTest and enter Play Mode first.");
        _test = Object.FindAnyObjectByType<ExplosionModuleGameplayTestController>();
        if (_test == null) throw new InvalidOperationException("Explosion Sandbox is not loaded.");
        _gun = Object.FindAnyObjectByType<GunWeapon>();
        _host = _gun.GetComponent<WeaponModuleHost>();
        _muzzle = (Transform)new SerializedObject(_gun).FindProperty("_muzzle").objectReferenceValue;
        _originalFireRate = new SerializedObject(_gun).FindProperty("_stats.FireRate").floatValue;
        _originalMuzzleRotation = _muzzle.rotation;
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
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("Play Mode stopped during verification.");
            if (!Steps.Peek().MoveNext())
            {
                Steps.Pop();
                if (Steps.Count == 0) Finish("PASS");
            }
            else if (Steps.Peek().Current is IEnumerator nested) Steps.Push(nested);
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
        Touch(TouchPhase.Ended);
        if (_gun != null)
        {
            var settings = new SerializedObject(_gun);
            settings.FindProperty("_stats.FireRate").floatValue = _originalFireRate;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        if (_muzzle != null) _muzzle.rotation = _originalMuzzleRotation;
        foreach (Object item in Temporary) if (item != null) Object.Destroy(item);
        Temporary.Clear();
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[ExplosionVerification] " + result);
    }

    private static IEnumerator Wait(float seconds)
    {
        float end = Time.time + seconds;
        do { yield return null; } while (Time.time < end);
    }

    private static void Touch(TouchPhase phase)
    {
        // UnityのLegacy Inputへ入力する。PlayerInputのプロパティやGunWeapon.Fireは直接呼ばない。
        typeof(Input).GetMethod("SimulateTouch", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(null, new object[] { new Touch { fingerId = 0, position = new Vector2(800, 400), phase = phase } });
    }

    private static IEnumerator Fire(float hold = 0.05f, float settle = 0.5f)
    {
        Touch(TouchPhase.Began);
        yield return Wait(hold);
        Touch(TouchPhase.Ended);
        yield return Wait(settle);
    }

    private static void Reset()
    {
        _test.ResetTargets();
        _probe?.ResetTracking();
        _comboBefore = GameManager.Instance.Combo;
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label + " | " + _test.Snapshot());
    }

    private static GunExplosionEffect[] Effects() => Resources.FindObjectsOfTypeAll<GunExplosionEffect>()
        .Where(effect => effect != null
            && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
        .ToArray();

    private static GunLaserEffect[] LaserEffects() => Resources.FindObjectsOfTypeAll<GunLaserEffect>()
        .Where(effect => effect != null
            && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
        .ToArray();

    private static void Check(string label, int[] counts, float[] damages, int combo)
    {
        for (int i = 0; i < counts.Length; i++)
        {
            var target = _test.Targets[i];
            Require(target.HitCount == counts[i], label + " hits " + i);
            Require(Mathf.Abs(target.MaxHp - target.Hp - damages[i]) < 0.01f, label + " damage " + i);
        }
        Require(GameManager.Instance.Combo - _comboBefore == combo, label + " combo");
        if (_probe != null)
        {
            Require(_probe.HitCount == counts.Sum(), label + " OnHit count");
            Require(Mathf.Abs(_probe.DamageSum - damages.Sum()) < 0.01f, label + " OnHit damage");
        }
        Record(label);
    }

    private static void Record(string label)
    {
        string line = label + " " + _test.Snapshot();
        Evidence.Add(line);
        Debug.Log("[ExplosionVerification] " + line);
    }

    private static IEnumerator Verify()
    {
        Touch(TouchPhase.Ended);
        _test.ReturnToTitle();
        yield return Wait(0.1f);
        GameManager.Instance.RequestStartGame();
        _test.AlignRange();
        yield return Wait(0.1f);
        Reset();
        yield return Fire();
        Check("no-module fallback", new[]{1,0,0,0,0}, new[]{10f,0,0,0,0}, 1);
        Require(Effects().Length == 0, "no-module effect count");

        var probePrefab = new GameObject("Explosion verification probe prefab");
        Temporary.Add(probePrefab);
        probePrefab.SetActive(false);
        probePrefab.AddComponent<ExplosionHitProbe>();
        var probeData = ScriptableObject.CreateInstance<UpgradeData>();
        Temporary.Add(probeData);
        probeData.target = WeaponKind.Gun;
        probeData.socketName = "muzzle";
        probeData.modulePrefab = probePrefab;
        GameManager.Instance.RequestUpgrade(probeData);
        _probe = _host.Modules.OfType<ExplosionHitProbe>().Single();

        _test.ApplyExplosion();
        var module = _host.Modules.OfType<ExplosionModule>().Single();
        var moduleSettings = new SerializedObject(module);
        Require(Mathf.Abs(moduleSettings.FindProperty("_projectileSpeed").floatValue - 30f) < 0.001f,
            "projectile speed 30m/s");
        var projectilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Project/Prefabs/Player/Module/ExplosionProjectile.prefab");
        var projectileMesh = projectilePrefab != null ? projectilePrefab.GetComponent<MeshFilter>() : null;
        var projectileRenderer = projectilePrefab != null ? projectilePrefab.GetComponent<MeshRenderer>() : null;
        var projectileMaterial = projectileRenderer != null ? projectileRenderer.sharedMaterial : null;
        Require(projectilePrefab != null
            && Vector3.Distance(projectilePrefab.transform.localScale, Vector3.one * 0.02f) < 0.0001f,
            "projectile cube size 0.02m");
        Require(projectileMesh != null && projectileMesh.sharedMesh != null
            && projectileMesh.sharedMesh.name == "Cube", "projectile cube mesh");
        Require(projectileMaterial != null && projectileMaterial.shader != null
            && projectileMaterial.shader.name.StartsWith("Universal Render Pipeline/")
            && projectileMaterial.HasProperty("_BaseColor")
            && projectileMaterial.GetColor("_BaseColor") == Color.red,
            "projectile red URP material");
        Require(module.transform.parent == _muzzle && module.transform.localPosition == Vector3.zero
            && module.transform.localRotation == Quaternion.identity, "socket local pose");
        Reset();
        yield return Fire();
        Check("basic + explosion / parent, dedupe, falloff 30", new[]{2,1,1,1,0}, new[]{110f,60,60,30,0}, 4);
        Require(Effects().Length == 1 && Effects()[0].IsPlaying, "one E5 burst");
        Require(Mathf.Abs(Effects()[0].PlaybackRadius - 2f) < 0.001f, "effect radius follows attack radius");
        Require(Vector3.Distance(Effects()[0].transform.position, _test.Targets[0].LastDamage.Point) < 0.001f, "effect impact position");
        ScreenCapture.CaptureScreenshot(Path.Combine(_outputDirectory, "explosion-gameplay.png"));
        yield return Wait(0.8f);
        Require(Effects().All(e => !e.IsPlaying && !e.gameObject.activeSelf), "natural completion after release");

        _test.ApplyExplosion();
        Require(_host.Modules.OfType<ExplosionModule>().Single() == module, "stack reuses module");
        Reset();
        yield return Fire();
        Check("stack 2 / falloff 40", new[]{2,1,1,1,0}, new[]{110f,80,80,40,0}, 4);

        var extraColliders = new GameObject("Overlap buffer growth colliders");
        Temporary.Add(extraColliders);
        extraColliders.transform.SetParent(_test.Targets[1].transform, false);
        extraColliders.layer = _test.Targets[1].gameObject.layer;
        for (int i=0; i<20; i++) extraColliders.AddComponent<BoxCollider>().size = Vector3.one * 0.1f;
        Physics.SyncTransforms();
        Reset();
        yield return Fire();
        Check("overlap buffer growth dedupe / falloff 40", new[]{2,1,1,1,0}, new[]{110f,80,80,40,0}, 4);
        Object.Destroy(extraColliders);

        yield return Wait(0.8f);
        var rotation = _muzzle.rotation;
        _muzzle.rotation = Quaternion.LookRotation(Vector3.up);
        Reset();
        yield return Fire(0.05f, 1.6f);
        Check("miss", new[]{0,0,0,0,0}, new[]{0f,0,0,0,0}, 0);
        Require(Effects().Any(e => e.IsPlaying), "miss fuse effect");
        yield return Wait(0.8f);
        Require(Effects().All(e => !e.IsPlaying), "miss fuse effect completed");
        _muzzle.rotation = rotation;

        var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Temporary.Add(blocker);
        blocker.name = "Non-Damageable test collider";
        blocker.layer = _test.Targets[0].gameObject.layer;
        blocker.transform.position = _muzzle.position + _muzzle.forward * 2f;
        Physics.SyncTransforms();
        Reset();
        yield return Fire();
        Check("non-Damageable collider passes through / falloff 40", new[]{1,1,1,1,0}, new[]{100f,80,80,40,0}, 3);
        Require(Effects().Count(e => e.IsPlaying) == 1, "non-Damageable collider does not suppress explosion");
        Object.Destroy(blocker);
        yield return Wait(0.1f);

        _test.ApplyLaser();
        Reset();
        yield return Fire();
        Check("laser + explosion / falloff 40", new[]{2,1,1,1,1}, new[]{130f,80,80,40,30}, 4);
        Require(LaserEffects().Length == 1, "laser effect coexistence");
        _gun.gameObject.SetActive(false);
        Require(Effects().All(e => !e.IsPlaying), "disable stops bursts");
        yield return Wait(0.1f);
        _gun.gameObject.SetActive(true);
        Reset();
        yield return Fire();
        Check("disable / re-enable / falloff 40", new[]{2,1,1,1,1}, new[]{130f,80,80,40,30}, 4);

        _test.ReturnToTitle();
        yield return Wait(0.1f);
        Require(_host.Modules.Count == 0 && Effects().All(e => !e.IsPlaying), "Title clears modules and effects");
        _probe = null;
        Reset();
        yield return Fire();
        Check("Title blocks firing", new[]{0,0,0,0,0}, new[]{0f,0,0,0,0}, 0);
        GameManager.Instance.RequestStartGame();
        yield return Wait(0.1f);
        Reset();
        yield return Fire();
        Check("session reset fallback", new[]{1,0,0,0,0}, new[]{10f,0,0,0,0}, 1);
        _test.ApplyExplosion();

        for (int repeat=0; repeat<2; repeat++)
        {
            Reset();
            yield return Fire(1.1f);
            int ticks = _test.Targets[1].HitCount;
            Require(ticks >= 4, "continuous fire ticks");
            Check("continuous repeat " + repeat + " / falloff 30", new[]{ticks*2,ticks,ticks,ticks,0}, new[]{ticks*110f,ticks*60f,ticks*60f,ticks*30f,0}, ticks*4);
            yield return Wait(0.8f);
            Require(Effects().All(e => !e.IsPlaying) && Effects().Length <= 4, "bounded reuse at 4 shots/sec");
            Require(Effects().Sum(e => e.GetComponentsInChildren<Renderer>(true).Length) == Effects().Length * 5, "five layers per effect");
        }

        // 発射レートをPlay中だけ上げ、プールの上限も検証。アセットには保存しない。
        var gs = new SerializedObject(_gun);
        gs.FindProperty("_stats.FireRate").floatValue = 100f;
        gs.ApplyModifiedPropertiesWithoutUndo();
        Reset();
        yield return Fire(0.2f);
        Require(Effects().Length == 8, "pool hard cap");
        gs.Update();
        gs.FindProperty("_stats.FireRate").floatValue = 4f;
        gs.ApplyModifiedPropertiesWithoutUndo();
        yield return Wait(0.8f);
        Require(Effects().All(e => !e.IsPlaying) && Effects().Sum(e => e.GetComponentsInChildren<Renderer>(true).Length) == 40, "saturated pool cleanup");
        Require(Resources.FindObjectsOfTypeAll<Material>().Count(m => m.shader.name == "VR2026/Effects/GunExplosion"
            && m.hideFlags == HideFlags.HideAndDontSave) == 40, "bounded E5 materials");
        Record("pool cap / completion");

        Object.Destroy(_gun.gameObject);
        yield return Wait(0.1f);
        Require(Effects().Length == 0, "weapon destruction releases E5");
        Require(Resources.FindObjectsOfTypeAll<Material>().All(m => m.shader.name != "VR2026/Effects/GunExplosion"
            || m.hideFlags != HideFlags.HideAndDontSave), "weapon destruction releases E5 materials");
        Require(LaserEffects().Length == 0, "weapon destruction releases E7");
        Record("weapon destruction cleanup");
    }
}
