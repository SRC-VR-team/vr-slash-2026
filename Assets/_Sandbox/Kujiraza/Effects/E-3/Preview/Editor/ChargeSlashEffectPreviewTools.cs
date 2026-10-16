using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>E-3 ため斬撃のプレビューシーン生成と、状態検証・連番キャプチャ。</summary>
public static class ChargeSlashEffectPreviewTools
{
    const string Root = "Assets/_Sandbox/Kujiraza/Effects/E-3";
    const string PrefabPath = "Assets/_Project/Prefabs/Effects/Slash/Charge/ChargeSlashEffect.prefab";
    const string ShaderPath = "Assets/_Project/Scripts/Shaders/ChargeSlash.shader";
    const string ScenePath = Root + "/Preview/ChargeSlashEffectPreview.unity";
    const string CaptureDirectory = "Temp/EffectPreview/E-3";
    static readonly Vector3 EffectPosition = new Vector3(0f, 1.3f, 0f);
    // Same convention as SwordSlashEffectPlayer: +Z = swing-plane normal, +Y = toward the target (here world forward).
    static readonly Quaternion EffectRotation =
        Quaternion.LookRotation(Quaternion.Euler(0f, 0f, -25f) * Vector3.up, Vector3.forward);
    static readonly Color Background = new Color(0.012f, 0.02f, 0.042f);

    /// <summary>prefab の Shader 参照を E-3 専用 Shader に合わせ、現在のフィールド名で保存し直す。</summary>
    [MenuItem("Tools/Effects/E-3/Update Prefab References")]
    public static void UpdatePrefabReferences()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var serialized = new SerializedObject(root.GetComponent<ChargeSlashEffect>());
            serialized.FindProperty("_shader").objectReferenceValue = shader;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    [MenuItem("Tools/Effects/E-3/Rebuild Preview Scene")]
    public static void BuildPreviewScene()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Camera camera = CreateCamera("Player View Camera", new Vector3(0.25f, 1.6f, -0.7f), EffectPosition + new Vector3(0f, -0.1f, 2.5f));
        camera.gameObject.tag = "MainCamera";

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        instance.transform.SetPositionAndRotation(EffectPosition, EffectRotation);

        var preview = new GameObject("Editor Preview").AddComponent<ChargeSlashEffectPreview>();
        var previewProperties = new SerializedObject(preview);
        previewProperties.FindProperty("_effect").objectReferenceValue = instance.GetComponent<ChargeSlashEffect>();
        previewProperties.ApplyModifiedPropertiesWithoutUndo();
        var projectile = new GameObject("Projectile Stand-in (Play Mode)").AddComponent<ChargeSlashProjectilePreview>();
        var projectileProperties = new SerializedObject(projectile);
        projectileProperties.FindProperty("_effect").objectReferenceValue = instance.GetComponent<ChargeSlashEffect>();
        projectileProperties.ApplyModifiedPropertiesWithoutUndo();
        new GameObject("Replay (Play Mode)").AddComponent<EffectPreviewReplayButton>();

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("[E-3] preview scene generated");
    }

    /// <summary>状態検証と、プレイヤー視点・斜め視点の連番キャプチャを1枚のシートに出力する。</summary>
    public static string ValidateAndCapture()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var prefabEffect = prefab != null ? prefab.GetComponent<ChargeSlashEffect>() : null;
        if (prefabEffect == null)
            throw new Exception("E-3 prefab missing");
        if (new SerializedObject(prefabEffect).FindProperty("_shader").objectReferenceValue == null)
            throw new Exception("E-3 prefab shader reference missing");

        // A preview scene keeps captures isolated from whatever scene the Editor has open.
        Scene scene = EditorSceneManager.NewPreviewScene();
        try
        {
            ValidateState(prefab, scene);
            return Capture(prefab, scene);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static void ValidateState(GameObject prefab, Scene scene)
    {
        var tick = typeof(ChargeSlashEffect).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic);
        var first = Spawn(prefab, scene);
        var second = Spawn(prefab, scene);

        // Play(): one stationary slash at the transform.
        first.Play();
        Require(first.IsPlaying && !first.IsEmitting && first.ActiveSlashCount == 1 && first.transform.childCount == 1,
            "Play initialization failed");
        first.Play();
        Require(first.transform.childCount == 1 && first.ActiveSlashCount == 1, "Replay created children");
        float duration = first.Duration;
        for (int i = 0; i < 200 && first.IsPlaying; i++)
            tick.Invoke(first, new object[] { 1f / 72f });
        Require(!first.IsPlaying && !first.gameObject.activeSelf, "Natural completion failed");

        // Play(Transform): the effect stays put and drops slashes along the projectile's path.
        first.transform.SetPositionAndRotation(EffectPosition, EffectRotation);
        Vector3 effectPosition = first.transform.position;
        var projectile = new GameObject("Projectile");
        SceneManager.MoveGameObjectToScene(projectile, scene);
        projectile.transform.position = effectPosition;
        first.Play(projectile.transform);
        Require(first.IsPlaying && first.IsEmitting && first.ActiveSlashCount == 1, "Play(projectile) failed");
        int peak = 0;
        Vector3 up = first.transform.up;
        for (int i = 0; i < 24; i++)
        {
            projectile.transform.position += up * (12f / 72f);
            tick.Invoke(first, new object[] { 1f / 72f });
            peak = Mathf.Max(peak, first.ActiveSlashCount);
        }
        Require(first.transform.position == effectPosition, "Effect moved itself");
        Require(peak >= 3, $"Projectile drops too few slashes ({peak})");
        Bounds bounds = first.GetComponentInChildren<MeshRenderer>(true).bounds;
        Require(IsFinite(bounds.center) && IsFinite(bounds.size) && bounds.Contains(projectile.transform.position - up * 0.5f),
            "Bounds do not cover the dropped slashes");
        projectile.SetActive(false);
        tick.Invoke(first, new object[] { 1f / 72f });
        Require(!first.IsEmitting && first.IsPlaying, "Emission did not end when the projectile was disabled");
        for (int i = 0; i < 200 && first.IsPlaying; i++)
            tick.Invoke(first, new object[] { 1f / 72f });
        Require(!first.IsPlaying && !first.gameObject.activeSelf, "Completion after projectile failed");

        projectile.SetActive(true);
        first.Play(projectile.transform);
        first.EndEmission();
        for (int i = 0; i < 200 && first.IsPlaying; i++)
            tick.Invoke(first, new object[] { 1f / 72f });
        Require(!first.IsPlaying, "EndEmission completion failed");
        Transform destroyed = projectile.transform;
        UnityEngine.Object.DestroyImmediate(projectile);
        first.Play(destroyed);
        tick.Invoke(first, new object[] { 1f / 72f });
        Require(!first.IsEmitting, "Destroyed projectile kept emitting");

        first.Play();
        Require(first.IsPlaying && first.gameObject.activeSelf, "Replay after completion failed");
        first.Stop();
        Require(!first.IsPlaying && !first.gameObject.activeSelf && first.ActiveSlashCount == 0, "Stop failed");

        first.Play();
        second.Play();
        second.Stop();
        Require(first.IsPlaying && !second.IsPlaying && first.transform.childCount == 1 && second.transform.childCount == 1,
            "Independent playback failed");

        for (int i = 0; i < 5; i++)
        {
            first.gameObject.SetActive(false);
            first.gameObject.SetActive(true);
        }
        Require(first.transform.childCount == 1, "Reenable created children");

        var missing = new GameObject("Missing Shader");
        SceneManager.MoveGameObjectToScene(missing, scene);
        missing.AddComponent<ChargeSlashEffect>().Play();
        Require(missing.transform.childCount == 0, "Missing shader created children");

        Debug.Log($"[E-3] PASS: play, replay, natural completion ({duration:0.00}s), projectile drops (peak {peak}), " +
            "effect stationary, end on disable/EndEmission/destroy, stop, independent, reenable x5, missing reference");
        UnityEngine.Object.DestroyImmediate(first.gameObject);
        UnityEngine.Object.DestroyImmediate(second.gameObject);
        UnityEngine.Object.DestroyImmediate(missing);
    }

    static string Capture(GameObject prefab, Scene scene)
    {
        float[] progresses = { 0.06f, 0.16f, 0.3f, 0.45f, 0.62f, 0.8f, 0.95f };
        const int width = 420;
        const int height = 280;
        var effect = Spawn(prefab, scene);
        effect.transform.SetPositionAndRotation(EffectPosition, EffectRotation);
        // ApplyEditorPreview is internal to the runtime assembly, so the Editor assembly reaches it by reflection.
        var applyPreview = typeof(ChargeSlashEffect).GetMethod("ApplyEditorPreview", BindingFlags.Instance | BindingFlags.NonPublic);
        Camera[] cameras =
        {
            CreateCamera("Player", new Vector3(0.25f, 1.6f, -0.7f), EffectPosition + new Vector3(0f, -0.1f, 2.2f)),
            CreateCamera("Oblique", new Vector3(3.8f, 2.4f, 0.2f), EffectPosition + new Vector3(0f, 0f, 1.8f))
        };
        foreach (Camera camera in cameras)
        {
            SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
            camera.scene = scene;
        }

        var sheet = new Texture2D(width * progresses.Length, height * cameras.Length, TextureFormat.RGB24, false);
        var texture = new RenderTexture(width, height, 24);
        var tile = new Texture2D(width, height, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            for (int row = 0; row < cameras.Length; row++)
            for (int column = 0; column < progresses.Length; column++)
            {
                applyPreview.Invoke(effect, new object[] { progresses[column] });
                cameras[row].targetTexture = texture;
                cameras[row].Render();
                cameras[row].targetTexture = null;
                RenderTexture.active = texture;
                tile.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tile.Apply();
                sheet.SetPixels(column * width, (cameras.Length - 1 - row) * height, width, height, tile.GetPixels());
            }
            sheet.Apply();
            Directory.CreateDirectory(CaptureDirectory);
            string path = Path.GetFullPath(Path.Combine(CaptureDirectory, "sheet.png"));
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            return path;
        }
        finally
        {
            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(sheet);
            UnityEngine.Object.DestroyImmediate(tile);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    static ChargeSlashEffect Spawn(GameObject prefab, Scene scene)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        return instance.GetComponent<ChargeSlashEffect>();
    }

    static Camera CreateCamera(string name, Vector3 position, Vector3 target)
    {
        var camera = new GameObject(name).AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Background;
        camera.fieldOfView = 70f;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 50f;
        camera.transform.position = position;
        camera.transform.LookAt(target);
        return camera;
    }

    static void Require(bool condition, string message)
    {
        if (!condition)
            throw new Exception("[E-3] " + message);
    }

    static bool IsFinite(Vector3 value) =>
        !float.IsNaN(value.x + value.y + value.z) && !float.IsInfinity(value.x + value.y + value.z);
}
