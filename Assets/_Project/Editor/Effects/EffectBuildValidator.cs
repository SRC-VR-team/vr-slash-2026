using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// #179 段階2 の Editor 専用ビルド前検証。
/// production effect prefab の必須 Shader/Material 参照と、
/// production prefab (GunWeapon / 武器モジュール) の型付き prefab 参照の欠落を検出してビルドを失敗させる。
/// </summary>
public sealed class EffectBuildValidator : IPreprocessBuildWithReport
{
    private const string EffectsRoot = "Assets/_Project/Prefabs/Effects";
    private const string ProjectPrefabsRoot = "Assets/_Project/Prefabs";
    private const string RuntimeScriptsRoot = "Assets/_Project/Scripts";
    private const string EffectPrefabSuffix = "EffectPrefab";
    private const string ErrorShaderName = "Hidden/InternalErrorShader";
    private static readonly string[] RequiredProductionEffectPrefabs =
    {
        "Assets/_Project/Prefabs/Effects/Slash/NormalSlashEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Enemy/EnemyHitEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Gun/GunExplosionEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Gun/GunLaserEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Gun/ChainLightningEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Gun/GunMuzzleEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Slash/Charge/ChargeSlashEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Slash/Charge/SwordChargeEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Gun/HomingLaserEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Gun/ShotgunMuzzleEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Gun/ShotgunTracerEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Enemy/EnemySlashHitEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Player/DrainEffect.prefab",
        "Assets/_Project/Prefabs/Effects/Enemy/LacerationEffect.prefab",
    };

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        ValidateProductionReferencesAndThrow();
    }

    /// <summary>Editor メニューから手動で検証する。</summary>
    [MenuItem("Tools/Effect Build Safety/Validate Production Prefab References")]
    public static void RunFromMenu()
    {
        ValidateProductionReferencesAndThrow();
    }

    /// <summary>バッチモード用エントリポイント (-executeMethod EffectBuildValidator.ValidateFromCommandLine)。</summary>
    public static void ValidateFromCommandLine()
    {
        ValidateProductionReferencesAndThrow();
    }

    /// <summary>
    /// 実行時コードの Shader.Find / Resources.Load 残存を報告する静的検査。
    /// </summary>
    [MenuItem("Tools/Effect Build Safety/Scan Runtime Name Lookups")]
    public static void ScanRuntimeNameLookups()
    {
        List<string> findings = FindRuntimeNameLookups();

        if (findings.Count == 0)
        {
            Debug.Log("[EffectBuildValidator] OK: 実行時コードに Shader.Find / Resources.Load は残っていません。");
            return;
        }

        for (int i = 0; i < findings.Count; i++)
        {
            Debug.LogError("[EffectBuildValidator] 実行時アセット参照: " + findings[i]);
        }
        Debug.LogError(
            "[EffectBuildValidator] 実行時コードに Shader.Find / Resources.Load が "
            + findings.Count + " 箇所残っています。");
    }

    private static List<string> FindRuntimeNameLookups()
    {
        var findings = new List<string>();
        string[] files = Directory.GetFiles(RuntimeScriptsRoot, "*.cs", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);

        for (int f = 0; f < files.Length; f++)
        {
            string file = files[f].Replace('\\', '/');
            string[] lines = File.ReadAllLines(files[f]);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.IndexOf("Shader.Find(", StringComparison.Ordinal) >= 0
                    || line.IndexOf("Resources.Load(", StringComparison.Ordinal) >= 0)
                {
                    findings.Add(file + "(" + (i + 1) + "): " + line.Trim());
                }
            }
        }

        return findings;
    }

    private static void ValidateProductionReferencesAndThrow()
    {
        var errors = new List<string>();
        int prefabCount = ValidateProductionReferences(errors);
        List<string> runtimeNameLookups = FindRuntimeNameLookups();
        for (int i = 0; i < runtimeNameLookups.Count; i++)
            errors.Add("実行時アセット参照: " + runtimeNameLookups[i]);

        if (errors.Count == 0)
        {
            Debug.Log(
                "[EffectBuildValidator] OK: 本番エフェクト関連 prefab "
                + prefabCount + " 件の参照はすべて設定済みです。");
            return;
        }

        foreach (string error in errors)
        {
            Debug.LogError("[EffectBuildValidator] " + error);
        }

        throw new BuildFailedException(
            "[EffectBuildValidator] 本番エフェクトの参照検証に失敗しました (エラー " + errors.Count + " 件)。");
    }

    private static int ValidateProductionReferences(List<string> errors)
    {
        List<string> prefabPaths = FindPrefabsUnder(ProjectPrefabsRoot);
        prefabPaths.Sort(StringComparer.Ordinal);

        for (int i = 0; i < RequiredProductionEffectPrefabs.Length; i++)
        {
            string requiredPath = RequiredProductionEffectPrefabs[i];
            if (AssetDatabase.LoadAssetAtPath<GameObject>(requiredPath) == null)
                errors.Add("必須本番エフェクト prefab がありません: " + requiredPath);
        }

        foreach (string path in prefabPaths)
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null)
            {
                errors.Add(path + ": prefab をロードできません");
                continue;
            }

            bool isEffectPrefab = path.StartsWith(EffectsRoot + "/", StringComparison.Ordinal);
            MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour == null)
                    continue;

                if (isEffectPrefab && behaviour is IPlayableEffect)
                    ValidateEffectShaderMaterial(path, behaviour, errors);

                if (behaviour is GunWeapon)
                    ValidateGunWeaponPrefabs(path, behaviour, errors);

                if (behaviour is IWeaponModule)
                    ValidateWeaponModulePrefabs(path, behaviour, errors);
            }
        }

        return prefabPaths.Count;
    }

    private static void ValidateEffectShaderMaterial(
        string prefabPath, MonoBehaviour behaviour, List<string> errors)
    {
        var so = new SerializedObject(behaviour);
        string componentName = behaviour.GetType().Name;

        bool hasReferenceField = false;
        if (so.FindProperty("_shader") != null)
        {
            hasReferenceField = true;
            RequireObjectReference(so, "_shader", prefabPath, componentName, errors);
        }
        if (so.FindProperty("_material") != null)
        {
            hasReferenceField = true;
            ValidateMaterialReference(so, "_material", prefabPath, componentName, errors);
        }
        if (!hasReferenceField)
            errors.Add(prefabPath + ": " + componentName + " に _shader / _material がありません");
    }

    private static void RequireObjectReference(
        SerializedObject so,
        string fieldName,
        string prefabPath,
        string componentName,
        List<string> errors)
    {
        SerializedProperty property = so.FindProperty(fieldName);
        if (property == null)
            return;

        if (property.objectReferenceValue == null)
        {
            errors.Add(prefabPath + ": " + componentName + "." + fieldName + " の参照が空です");
            return;
        }

        string assetPath = AssetDatabase.GetAssetPath(property.objectReferenceValue);
        if (string.IsNullOrEmpty(assetPath))
        {
            errors.Add(prefabPath + ": " + componentName + "." + fieldName + " が存在しないアセットを参照しています");
            return;
        }

        if (property.objectReferenceValue is Shader shader && IsInvalidShader(shader))
        {
            errors.Add(
                prefabPath + ": " + componentName + "." + fieldName
                + " が無効な Shader を参照しています: " + shader.name);
        }
    }

    private static void ValidateMaterialReference(
        SerializedObject so,
        string fieldName,
        string prefabPath,
        string componentName,
        List<string> errors)
    {
        SerializedProperty property = so.FindProperty(fieldName);
        if (property == null)
            return;

        Object reference = property.objectReferenceValue;
        if (reference == null)
        {
            errors.Add(prefabPath + ": " + componentName + "." + fieldName + " の参照が空です");
            return;
        }

        if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(reference)))
        {
            errors.Add(prefabPath + ": " + componentName + "." + fieldName + " が存在しないアセットを参照しています");
            return;
        }

        if (reference is Material material && IsInvalidShader(material.shader))
        {
            string shaderName = material.shader == null ? "(null)" : material.shader.name;
            errors.Add(
                prefabPath + ": " + componentName + "." + fieldName
                + " の Material が無効な Shader を参照しています: " + shaderName);
        }
    }

    private static bool IsInvalidShader(Shader shader)
    {
        return shader == null || !shader.isSupported || shader.name == ErrorShaderName;
    }

    private static void ValidateGunWeaponPrefabs(
        string prefabPath, MonoBehaviour behaviour, List<string> errors)
    {
        var so = new SerializedObject(behaviour);
        foreach (FieldInfo field in EnumerateSerializedFields(typeof(GunWeapon)))
        {
            if (!field.Name.EndsWith(EffectPrefabSuffix, StringComparison.Ordinal))
                continue;

            SerializedProperty property = so.FindProperty(field.Name);
            if (property == null)
                continue;

            if (property.objectReferenceValue == null)
            {
                errors.Add(
                    prefabPath + ": GunWeapon." + field.Name + " の prefab 参照が空です ("
                    + field.FieldType.Name + " 型の prefab を設定してください)");
                continue;
            }

            ValidateTypedPrefabReference(
                prefabPath, "GunWeapon", field, property.objectReferenceValue, errors);
        }
    }

    private static void ValidateWeaponModulePrefabs(
        string prefabPath, MonoBehaviour behaviour, List<string> errors)
    {
        var so = new SerializedObject(behaviour);
        string componentName = behaviour.GetType().Name;
        foreach (FieldInfo field in EnumerateSerializedFields(behaviour.GetType()))
        {
            if (field.Name != "_effectPrefab" && field.Name != "_projectilePrefab")
                continue;

            SerializedProperty property = so.FindProperty(field.Name);
            if (property == null)
                continue;

            if (property.objectReferenceValue == null)
            {
                errors.Add(prefabPath + ": " + componentName + "." + field.Name + " の prefab 参照が空です");
                continue;
            }

            ValidateModulePrefab(
                prefabPath, componentName, field, property.objectReferenceValue, errors);
        }
    }

    private static void ValidateTypedPrefabReference(
        string prefabPath,
        string componentName,
        FieldInfo field,
        Object reference,
        List<string> errors)
    {
        string assetPath = AssetDatabase.GetAssetPath(reference);
        if (string.IsNullOrEmpty(assetPath))
        {
            errors.Add(prefabPath + ": " + componentName + "." + field.Name + " が存在しないアセットを参照しています");
            return;
        }

        GameObject prefabRoot = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefabRoot == null)
        {
            errors.Add(
                prefabPath + ": " + componentName + "." + field.Name
                + " は prefab ではありません: " + assetPath);
            return;
        }

        Type expectedType = field.FieldType;
        if (expectedType == typeof(GameObject) || !typeof(Component).IsAssignableFrom(expectedType))
            return;

        if (prefabRoot.GetComponentInChildren(expectedType, true) == null)
        {
            errors.Add(
                prefabPath + ": " + componentName + "." + field.Name
                + " の参照先 " + assetPath + " に " + expectedType.Name + " コンポーネントがありません");
        }
    }

    private static void ValidateModulePrefab(
        string prefabPath,
        string componentName,
        FieldInfo field,
        Object reference,
        List<string> errors)
    {
        string assetPath = AssetDatabase.GetAssetPath(reference);
        if (string.IsNullOrEmpty(assetPath))
        {
            errors.Add(prefabPath + ": " + componentName + "." + field.Name + " が存在しないアセットを参照しています");
            return;
        }

        GameObject prefabRoot = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefabRoot == null)
        {
            errors.Add(
                prefabPath + ": " + componentName + "." + field.Name
                + " は prefab ではありません: " + assetPath);
            return;
        }

        if (field.Name != "_effectPrefab")
            return;

        Component[] components = prefabRoot.GetComponentsInChildren<Component>(true);
        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] is IPlayableEffect)
                return;
        }

        errors.Add(
            prefabPath + ": " + componentName + "._effectPrefab の参照先 " + assetPath
            + " に IPlayableEffect を持つコンポーネントがありません");
    }

    private static List<string> FindPrefabsUnder(string folder)
    {
        var paths = new List<string>();
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { folder });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!string.IsNullOrEmpty(path))
                paths.Add(path);
        }
        return paths;
    }

    private static IEnumerable<FieldInfo> EnumerateSerializedFields(Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type current = type;
        while (current != null && current != typeof(MonoBehaviour))
        {
            FieldInfo[] fields = current.GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                if (field.IsPublic || Attribute.IsDefined(field, typeof(SerializeField)))
                    yield return field;
            }
            current = current.BaseType;
        }
    }
}
