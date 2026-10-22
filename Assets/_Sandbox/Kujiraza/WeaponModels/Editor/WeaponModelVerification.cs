using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class WeaponModelVerification
{
    const string RigPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
    const string Output = "Temp/Agent244";
    static readonly List<string> Evidence = new List<string>();
    static readonly Dictionary<string, Vector3> FirePointPositions = new Dictionary<string, Vector3>
    {
        { "Laser", new Vector3(0f, 0.09128f, 0.24137f) },
        { "Chain", new Vector3(0.01146744f, 0.004295826f, 0.227369338f) },
        { "Shotgun", new Vector3(0f, 0.06216f, 0.27158f) },
        { "Explosion", new Vector3(-0.02382f, 0.02195f, 0.20574f) },
        { "Homing", new Vector3(0.01823695f, -0.00191510f, 0.20624066f) },
    };
    static IEnumerator _runtime;
    static WeaponModuleHost _gunHost;
    static WeaponModuleHost _swordHost;
    static DrainWeaponVisual _drain;
    static int _lastFrame;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Models/Verify Assets and Capture")]
    public static void VerifyAssets()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode first.");
        Directory.CreateDirectory(Output);
        Evidence.Clear();
        var rig = PrefabUtility.LoadPrefabContents(RigPath);
        try
        {
            Require(!AssetDatabase.GetDependencies(RigPath, true).Any(p =>
                p.StartsWith("Assets/_Incoming/") || p.StartsWith("Assets/_Sandbox/Umetake/")), "production-only model dependencies");
            Require(rig.GetComponentsInChildren<Transform>(true).All(t =>
                GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), "no missing scripts");
            var gun = rig.GetComponentInChildren<GunWeapon>(true).transform;
            var sword = rig.GetComponentInChildren<SwordWeapon>(true).transform;
            var skinned = gun.Find("Model").GetComponentInChildren<SkinnedMeshRenderer>();
            Require(skinned != null && skinned.bones.Length > 0 && skinned.bones.All(b => b != null), "gun skin and bones preserved");
            Require(gun.GetComponent<MeshRenderer>() == null && sword.GetComponent<MeshRenderer>() == null, "old mock renderers removed");
            Require(sword.Find("Model/Weapon_Sword/Module_Sword_Drain") != null, "Drain mesh present before acquisition");
            Require(sword.GetComponent<DrainWeaponVisual>() != null, "Drain state visual wired");
            var gunFields = new SerializedObject(gun.GetComponent<GunWeapon>());
            Require(gunFields.FindProperty("_triggerAnimationRoot").objectReferenceValue == gun.Find("Model").gameObject,
                "trigger animation targets model root");
            var triggerClip = gunFields.FindProperty("_triggerAnimationClip").objectReferenceValue as AnimationClip;
            Require(triggerClip != null && triggerClip.name == "Gun_Bones|Shoot_Trigger_Short" && !triggerClip.isLooping,
                "delivered one-shot trigger clip wired");
            Require(gunFields.FindProperty("_muzzle").objectReferenceValue == gun.Find("muzzle"), "muzzle reference preserved");
            var detector = sword.GetComponent<SwordSwingDetector>();
            Require(detector.BladeRoot == sword.Find("Root") && detector.BladeTip == sword.Find("Tip"), "blade references preserved");
            Require(Vector3.Distance(detector.BladeRoot.position, detector.BladeTip.position) > 0.6f, "blade segment has physical length");
            Require(sword.GetComponent<BoxCollider>().size.y * sword.lossyScale.y > 1f, "collider follows new sword dimensions");

            Capture(gun, "Gun-base", 0.27f);
            Capture(sword, "Sword-base", 0.7f);
            foreach (var data in Upgrades())
            {
                var weapon = data.target == WeaponKind.Gun ? gun : sword;
                var instance = Object.Instantiate(data.modulePrefab, weapon.Find(data.socketName), false);
                instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (data.name == "Drain" || data.name == "Revenge")
                {
                    Require(instance.GetComponentsInChildren<MeshRenderer>(true).Length == 0, data.name + " has no duplicate mesh");
                    continue;
                }
                string meshName = MeshName(data.name);
                var visual = instance.transform.Find(meshName);
                Require(visual != null && visual.gameObject.activeSelf, data.name + " has production mesh");
                string assetPath = "Assets/_Project/Models/Weapons/"
                    + (data.target == WeaponKind.Gun ? "Gun/Weapon_Gun.fbx" : "Sword/Weapon_Blade_V2.fbx");
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath).transform.Find(meshName);
                Matrix4x4 expected = weapon.Find("Model").localToWorldMatrix
                    * Matrix4x4.TRS(source.localPosition, source.localRotation, source.localScale);
                foreach (var point in new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.forward })
                    Require(Vector3.Distance(expected.MultiplyPoint3x4(point), visual.TransformPoint(point)) < 0.0001f,
                        data.name + " common-origin alignment " + point);
                Require(visual.GetComponent<MeshFilter>().sharedMesh == source.GetComponent<MeshFilter>().sharedMesh,
                    data.name + " uses delivered mesh");
                if (data.target == WeaponKind.Gun)
                {
                    var firePoint = instance.transform.Find("FirePoint");
                    Require(firePoint != null && instance.GetComponentsInChildren<Transform>(true).Count(t => t.name == "FirePoint") == 1,
                        data.name + " has one direct-child FirePoint");
                    Require(firePoint.GetComponents<Component>().Length == 1 && firePoint.localScale == Vector3.one,
                        data.name + " FirePoint is transform-only with unit local scale");
                    var module = instance.GetComponents<MonoBehaviour>().Single(m => m is IWeaponModule);
                    Require(new SerializedObject(module).FindProperty("_firePoint").objectReferenceValue == firePoint,
                        data.name + " module references its own FirePoint");
                    Vector3 expectedPosition = gun.TransformPoint(FirePointPositions[data.name] / gun.lossyScale.x);
                    Require(Vector3.Distance(firePoint.position, expectedPosition) < 0.00001f
                        && Vector3.Dot(firePoint.forward, gun.forward) > 0.99999f,
                        data.name + " FirePoint matches authored position and gun forward");
                }
            }
            foreach (var visual in rig.GetComponentsInChildren<DrainWeaponVisual>(true))
            {
                var fields = new SerializedObject(visual);
                ((Renderer)fields.FindProperty("_renderer").objectReferenceValue).sharedMaterial =
                    (Material)fields.FindProperty("_activeMaterial").objectReferenceValue;
            }
            Capture(gun, "Gun-all", 0.27f);
            Capture(sword, "Sword-all", 0.7f);
            foreach (var material in rig.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null))
                Require(material.shader != null && !ShaderUtil.ShaderHasError(material.shader), "shader valid: " + material.name);
            Result = "PASS (assets)";
            File.WriteAllLines(Output + "/assets-result.txt", new[] { Result }.Concat(Evidence));
        }
        finally { PrefabUtility.UnloadPrefabContents(rig); }
        Debug.Log("[WeaponModels244] " + Result);
    }

    [MenuItem("Tools/Weapon Models/Verify Runtime in Play Mode")]
    public static void VerifyRuntime()
    {
        if (!EditorApplication.isPlaying || _runtime != null)
            throw new InvalidOperationException("Enter Play Mode in a weapon Sandbox first.");
        var gun = Object.FindAnyObjectByType<GunWeapon>(FindObjectsInactive.Include);
        var sword = Object.FindAnyObjectByType<SwordWeapon>(FindObjectsInactive.Include);
        if (gun == null || sword == null || GameManager.Instance == null)
            throw new InvalidOperationException("Real PlayerRig and GameManager are required.");
        _gunHost = gun.GetComponent<WeaponModuleHost>();
        _swordHost = sword.GetComponent<WeaponModuleHost>();
        _drain = sword.GetComponent<DrainWeaponVisual>();
        Evidence.Clear();
        Result = "Running";
        _runtime = RuntimeSteps();
        _lastFrame = -1;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (Time.frameCount == _lastFrame)
            return;
        _lastFrame = Time.frameCount;
        try
        {
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Play Mode stopped during verification.");
            if (!_runtime.MoveNext())
                Finish("PASS (runtime)");
        }
        catch (Exception e) { Finish("FAIL: " + e); }
    }

    static IEnumerator RuntimeSteps()
    {
        Require(_gunHost.Modules.Count == 0 && _swordHost.Modules.Count == 0, "initially no modules");
        Require(DrainMaterial().name == "Module_Sword_Drain", "Drain initially non-emissive");
        foreach (var data in Upgrades())
            GameManager.Instance.RequestUpgrade(data);
        yield return null;
        Require(_gunHost.Modules.Count == 5 && _swordHost.Modules.Count == 5, "all ten upgrades route to the correct weapons");
        Require(_gunHost.Modules.All(m => ((MonoBehaviour)m).transform.Find("FirePoint") != null)
            && _gunHost.GetComponentsInChildren<Transform>(true).Count(t => t.name == "FirePoint") == 5,
            "each equipped gun module carries one FirePoint");
        Require(DrainMaterial().name == "Module_Sword_Drain_Active", "Drain emits after acquisition");
        var ids = _gunHost.Modules.Concat(_swordHost.Modules).Select(m => ((MonoBehaviour)m).GetInstanceID()).ToArray();
        int meshCount = MeshCount();
        foreach (var data in Upgrades())
            GameManager.Instance.RequestUpgrade(data);
        yield return null;
        Require(ids.SequenceEqual(_gunHost.Modules.Concat(_swordHost.Modules).Select(m => ((MonoBehaviour)m).GetInstanceID())),
            "reacquisition retains the same ten instances");
        Require(MeshCount() == meshCount, "reacquisition does not duplicate meshes");
        Require(_gunHost.GetComponentsInChildren<Transform>(true).Count(t => t.name == "FirePoint") == 5,
            "reacquisition does not duplicate FirePoints");
        _gunHost.enabled = false;
        _swordHost.enabled = false;
        _drain.enabled = false;
        yield return null;
        _gunHost.enabled = true;
        _swordHost.enabled = true;
        _drain.enabled = true;
        yield return null;
        Require(_gunHost.Modules.Count == 5 && _swordHost.Modules.Count == 5 && MeshCount() == meshCount, "disable/re-enable has no accumulation");
        Require(DrainMaterial().name == "Module_Sword_Drain_Active", "Drain restores acquired state after re-enable");

        var pulse = _gunHost.GetComponentInChildren<WeaponEmissionPulse>();
        var fields = new SerializedObject(pulse);
        var renderer = (Renderer)fields.FindProperty("_renderer").objectReferenceValue;
        int index = fields.FindProperty("_materialIndex").intValue;
        var properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties, index);
        float minimum = float.PositiveInfinity;
        float maximum = float.NegativeInfinity;
        float start = Time.time;
        while (Time.time < start + 1.1f)
        {
            renderer.GetPropertyBlock(properties, index);
            float intensity = properties.GetColor("_EmissionColor").r;
            minimum = Mathf.Min(minimum, intensity);
            maximum = Mathf.Max(maximum, intensity);
            yield return null;
        }
        Require(maximum - minimum > 0.2f, "emission intensity changes over time");
        int materials = Resources.FindObjectsOfTypeAll<Material>().Length;
        pulse.enabled = false;
        yield return null;
        renderer.GetPropertyBlock(properties, index);
        Require(properties.isEmpty, "pulse clears its override when disabled");
        pulse.enabled = true;
        yield return null;
        Require(Resources.FindObjectsOfTypeAll<Material>().Length == materials, "pulse re-enable does not instantiate materials");

        GameManager.Instance.ReportPlayerDamaged(GameManager.Instance.MaxHp);
        GameManager.Instance.RequestReturnToTitle();
        yield return null;
        yield return null;
        Require(GameManager.Instance.Phase == GamePhase.Title, "returned to Title");
        Require(_gunHost.Modules.Count == 0 && _swordHost.Modules.Count == 0, "Title removes all modules");
        Require(_gunHost.GetComponentsInChildren<Transform>(true).All(t => t.name != "FirePoint"), "Title removes module FirePoints");
        Require(DrainMaterial().name == "Module_Sword_Drain", "Title restores unacquired Drain material");
        GameManager.Instance.RequestStartGame();
        yield return null;
        foreach (var data in Upgrades())
            GameManager.Instance.RequestUpgrade(data);
        yield return null;
        Require(_gunHost.Modules.Count == 5 && _swordHost.Modules.Count == 5 && MeshCount() == meshCount, "second session reattaches without accumulation");
        Require(DrainMaterial().name == "Module_Sword_Drain_Active", "second session restores Drain emission");
    }

    static void Finish(string result)
    {
        EditorApplication.update -= Tick;
        _runtime = null;
        if (_gunHost != null) _gunHost.enabled = true;
        if (_swordHost != null) _swordHost.enabled = true;
        if (_drain != null) _drain.enabled = true;
        Result = result;
        Directory.CreateDirectory(Output);
        File.WriteAllLines(Output + "/runtime-result.txt", new[] { result }.Concat(Evidence));
        Debug.Log("[WeaponModels244] " + result);
    }

    static Material DrainMaterial() => _swordHost.transform.Find("Model/Weapon_Sword/Module_Sword_Drain").GetComponent<Renderer>().sharedMaterial;
    static int MeshCount() => _gunHost.GetComponentsInChildren<MeshFilter>(true).Length + _swordHost.GetComponentsInChildren<MeshFilter>(true).Length;
    static UpgradeData[] Upgrades() => AssetDatabase.FindAssets("t:UpgradeData", new[] { "Assets/_Project/Data/Upgrades" })
        .Select(g => AssetDatabase.LoadAssetAtPath<UpgradeData>(AssetDatabase.GUIDToAssetPath(g))).OrderBy(d => d.name).ToArray();

    static string MeshName(string name)
    {
        switch (name)
        {
            case "Chain": return "Module_Gun_Chain";
            case "SwordExplosion": return "Module_Sword_Explosion";
            case "DoT": return "Module_Sword_DoT";
            case "Charge": return "Module_Sword_Charge";
            default: return "Module_Gun_" + name;
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        Evidence.Add(message);
    }

    static void Capture(Transform weapon, string name, float size)
    {
        Scene scene = weapon.gameObject.scene;
        var camera = new GameObject("Capture244").AddComponent<Camera>();
        SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
        camera.scene = scene;
        var bounds = weapon.Find("Model").GetComponentsInChildren<Renderer>().First().bounds;
        foreach (var renderer in weapon.Find("Model").GetComponentsInChildren<Renderer>())
            bounds.Encapsulate(renderer.bounds);
        camera.transform.position = bounds.center + weapon.right * 3f;
        camera.transform.rotation = Quaternion.LookRotation(bounds.center - camera.transform.position, weapon.up);
        camera.orthographic = true;
        camera.orthographicSize = size;
        camera.cullingMask = 1 << 30;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.2f, 0.22f, 0.25f);
        var light = new GameObject("CaptureKey244").AddComponent<Light>();
        SceneManager.MoveGameObjectToScene(light.gameObject, scene);
        light.type = LightType.Directional;
        light.intensity = 2f;
        light.transform.rotation = Quaternion.LookRotation(-weapon.right + weapon.forward - weapon.up);
        var target = new RenderTexture(900, 900, 24);
        var texture = new Texture2D(900, 900, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        var lines = weapon.GetComponentsInChildren<LineRenderer>(true);
        bool[] lineStates = lines.Select(l => l.enabled).ToArray();
        var objects = weapon.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject).ToArray();
        int[] layers = objects.Select(o => o.layer).ToArray();
        foreach (var go in objects) go.layer = 30;
        foreach (var line in lines) line.enabled = false;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, 900, 900), 0, 0);
            texture.Apply();
            File.WriteAllBytes(Output + "/" + name + ".png", texture.EncodeToPNG());
        }
        finally
        {
            for (int i = 0; i < lines.Length; i++) lines[i].enabled = lineStates[i];
            for (int i = 0; i < objects.Length; i++) objects[i].layer = layers[i];
            camera.targetTexture = null;
            RenderTexture.active = previous;
            Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(light.gameObject);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(texture);
        }
    }
}
