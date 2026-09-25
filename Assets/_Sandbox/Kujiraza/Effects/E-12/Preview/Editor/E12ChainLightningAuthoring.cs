#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class E12ChainLightningAuthoring
{
    const string Root = "Assets/_Sandbox/Kujiraza/Effects/E-12";
    const string RuntimePath = Root + "/Runtime";
    const string MaterialsPath = Root + "/Materials";
    const string PrefabsPath = Root + "/Prefabs";
    const string PreviewPath = Root + "/Preview";
    const string ShaderName = "Kujiraza/E12LightningAdditive";
    const string MaterialPath = MaterialsPath + "/E12LightningAdditive.mat";
    const string TargetMaterialPath = PreviewPath + "/E12PreviewTarget.mat";
    const string PrefabPath = PrefabsPath + "/E12_ChainLightningEffect.prefab";
    const string ScenePath = PreviewPath + "/E12ChainLightningPreview.unity";
    const string ProductionShaderPath =
        "Assets/_Project/Scripts/Shaders/ChainLightningAdditive.shader";
    const string ProductionMaterialPath =
        "Assets/_Project/Materials/Effects/ChainLightning/ChainLightningGlow.mat";
    const string ProductionPrefabPath =
        "Assets/_Project/Prefabs/Effects/ChainLightning/ChainLightningEffect.prefab";
    const string ProductionScenePath =
        PreviewPath + "/E12ProductionChainLightningPreview.unity";

    public static string CreateAssetsAndScene()
    {
        EnsureFolder(Root);
        EnsureFolder(RuntimePath);
        EnsureFolder(MaterialsPath);
        EnsureFolder(PrefabsPath);
        EnsureFolder(PreviewPath);

        Shader effectShader = Shader.Find(ShaderName);
        Shader targetShader = Shader.Find("Universal Render Pipeline/Lit");
        if (effectShader == null || targetShader == null)
            return "SHADER_NOT_FOUND effect=" + (effectShader != null) + " target=" + (targetShader != null);

        Material lineMaterial = CreateOrUpdateMaterial(MaterialPath, effectShader);
        Material targetMaterial = CreateOrUpdateMaterial(TargetMaterialPath, targetShader);
        ApplyTargetMaterialProperties(targetMaterial);

        CreatePrefab(lineMaterial);
        CreatePreviewScene(lineMaterial, targetMaterial);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "E12_ASSETS_READY";
    }

    public static string SetPreviewProgress(float progress)
    {
        E12ChainLightningPreviewController controller =
            Object.FindAnyObjectByType<E12ChainLightningPreviewController>();
        if (controller == null)
            return "NO_PREVIEW_CONTROLLER";

        controller.ShowPreview(progress);
        return "PREVIEW_SET_" + progress.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string ClearPreview()
    {
        E12ChainLightningPreviewController controller =
            Object.FindAnyObjectByType<E12ChainLightningPreviewController>();
        if (controller == null)
            return "NO_PREVIEW_CONTROLLER";

        E12ChainLightningEffect effect = controller.GetComponent<E12ChainLightningEffect>();
        if (effect == null)
            return "NO_EFFECT";

        MethodInfo clear = typeof(E12ChainLightningEffect).GetMethod(
            "ClearEditorPreview",
            BindingFlags.Instance | BindingFlags.NonPublic
        );
        if (clear == null)
            return "NO_CLEAR_METHOD";

        clear.Invoke(effect, null);
        return "PREVIEW_CLEARED";
    }

    public static string CapturePreview(string relativePath, int width, int height)
    {
        Camera camera = GameObject.Find("PreviewCamera")?.GetComponent<Camera>();
        if (camera == null)
            return "NO_PREVIEW_CAMERA";

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string allowedRoot = Path.GetFullPath(
            Path.Combine(projectRoot, "Temp", "EffectPreview", "E-12")
        );
        string fullPath = Path.GetFullPath(Path.Combine(projectRoot, relativePath));
        if (!fullPath.StartsWith(
                allowedRoot + Path.DirectorySeparatorChar,
                System.StringComparison.OrdinalIgnoreCase))
        {
            return "PATH_OUTSIDE_E12_TEMP";
        }

        string directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        RenderTexture renderTexture = RenderTexture.GetTemporary(
            width,
            height,
            24,
            RenderTextureFormat.ARGB32
        );
        RenderTexture previous = RenderTexture.active;
        Texture2D texture = new Texture2D(
            width,
            height,
            TextureFormat.RGBA32,
            false,
            false
        );

        try
        {
            camera.targetTexture = renderTexture;
            camera.Render();
            RenderTexture.active = renderTexture;
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            texture.Apply();
            File.WriteAllBytes(fullPath, texture.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(renderTexture);
            Object.DestroyImmediate(texture);
        }

        return "CAPTURE_WRITTEN_" + fullPath;
    }

    public static string MigrateProductionAndCreatePreview()
    {
        Shader productionShader = AssetDatabase.LoadAssetAtPath<Shader>(ProductionShaderPath);
        if (productionShader == null)
            return "PRODUCTION_SHADER_NOT_FOUND";

        Material productionMaterial =
            AssetDatabase.LoadAssetAtPath<Material>(ProductionMaterialPath);
        if (productionMaterial == null)
            return "PRODUCTION_MATERIAL_NOT_FOUND";

        productionMaterial.shader = productionShader;
        productionMaterial.shaderKeywords = System.Array.Empty<string>();
        productionMaterial.SetColor("_BaseColor", Color.white);
        productionMaterial.SetFloat("_Intensity", 1f);
        productionMaterial.SetFloat("_EdgeSoftness", 0.36f);
        EditorUtility.SetDirty(productionMaterial);
        AssetDatabase.SaveAssets();

        GameObject root = PrefabUtility.LoadPrefabContents(ProductionPrefabPath);
        if (root == null)
            return "PRODUCTION_PREFAB_NOT_FOUND";

        try
        {
            for (int i = root.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            ChainLightningEffect effect = root.GetComponent<ChainLightningEffect>();
            if (effect == null)
                return "PRODUCTION_COMPONENT_NOT_FOUND";

            var serialized = new SerializedObject(effect);
            SerializedProperty lineMaterialProperty = serialized.FindProperty("lineMaterial");
            if (lineMaterialProperty == null)
                return "PRODUCTION_LINE_MATERIAL_PROPERTY_NOT_FOUND";

            lineMaterialProperty.objectReferenceValue = productionMaterial;
            ApplyProductionVisualDefaults(serialized);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, ProductionPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Shader targetShader = Shader.Find("Universal Render Pipeline/Lit");
        if (targetShader == null)
            return "PRODUCTION_TARGET_SHADER_NOT_FOUND";

        Material targetMaterial = CreateOrUpdateMaterial(TargetMaterialPath, targetShader);
        ApplyTargetMaterialProperties(targetMaterial);
        CreateProductionPreviewScene(targetMaterial);
        return "PRODUCTION_MIGRATION_READY";
    }

    public static string SetProductionPreviewProgress(float progress)
    {
        E12ProductionChainLightningPreviewController controller =
            Object.FindAnyObjectByType<E12ProductionChainLightningPreviewController>();
        if (controller == null)
            return "NO_PRODUCTION_PREVIEW_CONTROLLER";

        controller.ShowPreview(progress);
        return "PRODUCTION_PREVIEW_SET_" +
            progress.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    static Material CreateOrUpdateMaterial(string path, Shader shader)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }

        EditorUtility.SetDirty(material);
        return material;
    }

    static void ApplyProductionVisualDefaults(SerializedObject serialized)
    {
        SetInt(serialized, "maxSegments", 7);
        SetFloat(serialized, "duration", 0.28f);
        SetInt(serialized, "pointCount", 26);
        SetFloat(serialized, "jitterRadius", 0.075f);
        SetFloat(serialized, "zigzagRadius", 0.034f);
        SetFloat(serialized, "arcRadius", 0.1f);
        SetFloat(serialized, "strandSpread", 0.06f);
        SetFloat(serialized, "linkFullWidthLength", 3f);
        SetFloat(serialized, "minWidthScale", 0.7f);
        SetFloat(serialized, "glowWidth", 0.24f);
        SetFloat(serialized, "haloWidth", 0.085f);
        SetFloat(serialized, "coreWidth", 0.022f);
        SetFloat(serialized, "strandWidth", 0.016f);
        SetFloat(serialized, "flashSize", 0.2f);
        SetFloat(serialized, "sparkWidth", 0.011f);
        SetFloat(serialized, "sparkLength", 0.3f);
        SetFloat(serialized, "sparkContactOffset", 0.03f);
        SetColor(serialized, "glowColor", new Color(0.02f, 0.55f, 3.4f, 0.4f));
        SetColor(serialized, "haloColor", new Color(0.08f, 0.62f, 4.2f, 0.7f));
        SetColor(serialized, "coreColor", new Color(1.05f, 1.2f, 1.4f, 1f));
        SetColor(serialized, "warmColor", new Color(1f, 0.8f, 0.25f, 0.85f));
        SetColor(serialized, "sparkGlowColor", new Color(0.06f, 0.75f, 3.2f, 0.92f));
    }

    static void SetInt(SerializedObject serialized, string name, int value)
    {
        SerializedProperty property = serialized.FindProperty(name);
        if (property != null)
            property.intValue = value;
    }

    static void SetFloat(SerializedObject serialized, string name, float value)
    {
        SerializedProperty property = serialized.FindProperty(name);
        if (property != null)
            property.floatValue = value;
    }

    static void SetColor(SerializedObject serialized, string name, Color value)
    {
        SerializedProperty property = serialized.FindProperty(name);
        if (property != null)
            property.colorValue = value;
    }

    static void ApplyTargetMaterialProperties(Material material)
    {
        material.SetColor("_BaseColor", new Color(0.07f, 0.085f, 0.11f, 1f));
        material.SetColor("_EmissionColor", new Color(0.005f, 0.01f, 0.02f, 1f));
        material.SetFloat("_Metallic", 0.1f);
        material.SetFloat("_Smoothness", 0.12f);
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(material);
    }

    static void CreatePrefab(Material lineMaterial)
    {
        var root = new GameObject("E12 Chain Lightning Effect");
        var effect = root.AddComponent<E12ChainLightningEffect>();
        var serialized = new SerializedObject(effect);
        serialized.FindProperty("lineMaterial").objectReferenceValue = lineMaterial;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
    }

    static void CreatePreviewScene(Material lineMaterial, Material targetMaterial)
    {
        Scene scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene,
            NewSceneMode.Single
        );

        CreateCamera(scene);
        CreateLight();
        CreateTargets(
            scene,
            targetMaterial,
            E12ChainLightningPreviewController.ChainPoints
        );

        GameObject effectAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (effectAsset == null)
            return;

        GameObject effectObject = PrefabUtility.InstantiatePrefab(effectAsset, scene) as GameObject;
        if (effectObject == null)
            return;

        effectObject.name = "E12 Chain Lightning Effect";
        effectObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var controllerObject = new GameObject("E12 Preview Controller");
        SceneManager.MoveGameObjectToScene(controllerObject, scene);
        var controller = controllerObject.AddComponent<E12ChainLightningPreviewController>();
        var serialized = new SerializedObject(controller);
        serialized.FindProperty("effect").objectReferenceValue =
            effectObject.GetComponent<E12ChainLightningEffect>();
        serialized.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = controllerObject;
        SceneView.lastActiveSceneView?.FrameSelected();

        controller.ShowPreview(0.28f);
    }

    static void CreateProductionPreviewScene(Material targetMaterial)
    {
        Scene scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene,
            NewSceneMode.Single
        );

        CreateCamera(scene);
        CreateLight();
        CreateTargets(
            scene,
            targetMaterial,
            E12ProductionChainLightningPreviewController.ChainPoints
        );

        GameObject effectAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ProductionPrefabPath);
        if (effectAsset == null)
            return;

        GameObject effectA = PrefabUtility.InstantiatePrefab(effectAsset, scene) as GameObject;
        if (effectA == null)
            return;
        effectA.name = "Production Chain Lightning Effect";
        effectA.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        GameObject effectB = PrefabUtility.InstantiatePrefab(effectAsset, scene) as GameObject;
        if (effectB == null)
            return;
        effectB.name = "Production Validation Instance B";
        effectB.transform.SetPositionAndRotation(
            new Vector3(0f, 4f, 0f),
            Quaternion.identity
        );

        var controllerObject = new GameObject("Production E12 Preview Controller");
        SceneManager.MoveGameObjectToScene(controllerObject, scene);
        var controller =
            controllerObject.AddComponent<E12ProductionChainLightningPreviewController>();
        var controllerSerialized = new SerializedObject(controller);
        controllerSerialized.FindProperty("effect").objectReferenceValue =
            effectA.GetComponent<ChainLightningEffect>();
        controllerSerialized.ApplyModifiedPropertiesWithoutUndo();

        var validationObject = new GameObject("Production E12 Validation Runner");
        SceneManager.MoveGameObjectToScene(validationObject, scene);
        var validation = validationObject.AddComponent<E12ProductionValidationRunner>();
        var validationSerialized = new SerializedObject(validation);
        validationSerialized.FindProperty("effectA").objectReferenceValue =
            effectA.GetComponent<ChainLightningEffect>();
        validationSerialized.FindProperty("effectB").objectReferenceValue =
            effectB.GetComponent<ChainLightningEffect>();
        validationSerialized.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ProductionScenePath);
        Selection.activeGameObject = controllerObject;
        SceneView.lastActiveSceneView?.FrameSelected();

        controller.ShowPreview(0.28f);
    }

    static void CreateCamera(Scene scene)
    {
        var cameraObject = new GameObject("PreviewCamera");
        SceneManager.MoveGameObjectToScene(cameraObject, scene);
        cameraObject.tag = "MainCamera";

        Camera camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.006f, 0.009f, 0.016f, 1f);
        camera.fieldOfView = 34f;
        camera.nearClipPlane = 0.03f;
        camera.farClipPlane = 40f;
        camera.allowHDR = true;

        Vector3 cameraPosition = new Vector3(0.08f, 0.46f, -3.55f);
        Vector3 lookAt = new Vector3(0.16f, 0.22f, 0.12f);
        cameraObject.transform.SetPositionAndRotation(
            cameraPosition,
            Quaternion.LookRotation(lookAt - cameraPosition)
        );
    }

    static void CreateLight()
    {
        var lightObject = new GameObject("Preview Fill Light");
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 0.35f;
        light.color = new Color(0.56f, 0.68f, 0.92f, 1f);
        lightObject.transform.rotation = Quaternion.Euler(28f, -24f, 0f);
    }

    static void CreateTargets(Scene scene, Material targetMaterial, Vector3[] points)
    {
        for (int i = 0; i < points.Length; i++)
        {
            CreateTarget(
                scene,
                targetMaterial,
                i == 0 ? "First Hit" : "Chain Target " + i,
                points[i],
                i == 0 ? 0.14f : 0.11f + 0.008f * (i % 3)
            );
        }
    }

    static void CreateTarget(
        Scene scene,
        Material targetMaterial,
        string name,
        Vector3 position,
        float scale)
    {
        GameObject target = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        target.name = name;
        SceneManager.MoveGameObjectToScene(target, scene);
        target.transform.position = position;
        target.transform.localScale = Vector3.one * scale;

        Collider collider = target.GetComponent<Collider>();
        if (collider != null)
            Object.DestroyImmediate(collider);

        MeshRenderer renderer = target.GetComponent<MeshRenderer>();
        if (renderer != null)
            renderer.sharedMaterial = targetMaterial;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = path;
        var segments = new List<string>();
        while (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            segments.Add(System.IO.Path.GetFileName(parent));
            parent = System.IO.Path.GetDirectoryName(parent)?.Replace('\\', '/');
        }

        segments.Reverse();
        string current = parent;
        for (int i = 0; i < segments.Count; i++)
        {
            current = string.IsNullOrEmpty(current)
                ? segments[i]
                : current + "/" + segments[i];
            if (!AssetDatabase.IsValidFolder(current))
                AssetDatabase.CreateFolder(
                    System.IO.Path.GetDirectoryName(current)?.Replace('\\', '/'),
                    System.IO.Path.GetFileName(current)
                );
        }
    }
}
#endif
