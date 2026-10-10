using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>#164専用。既存テンプレートから検証環境をUnity APIで作る。</summary>
public static class RevengeModuleSceneBuilder
{
    private const string Root = "Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Revenge";
    public const string ScenePath = Root + "/SwordRevengeGameplayTest.unity";
    private const string ReferenceScenePath =
        "Assets/_Sandbox/Kujiraza/WeaponModules/Sword/SlashEffect/SwordSlashEffectGameplayTest.unity";
    private const string PrefabPath = "Assets/_Project/Prefabs/Player/Module/RevengeModule.prefab";

    [MenuItem("Tools/Weapon Modules/Revenge/Build Assets and Test Scene")]
    public static void Build()
    {
        RequireIdle();
        if (new[] { PrefabPath, ScenePath }
            .Any(path => File.Exists(path) || File.Exists(path + ".meta")))
            throw new InvalidOperationException("Revenge assets already exist; rebuild must be explicit.");

        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("RevengeModule");
            SceneManager.MoveGameObjectToScene(root, preview);
            root.AddComponent<RevengeModule>();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }

        var upgrade = AssetDatabase.LoadAssetAtPath<UpgradeData>(
            "Assets/_Project/Data/Upgrades/Revenge.asset");
        upgrade.modulePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        upgrade.description = "HPが最大HPの30%以下のとき、剣の攻撃力が1.5倍になるモジュール。";
        EditorUtility.SetDirty(upgrade);
        var catalog = AssetDatabase.LoadAssetAtPath<UpgradeCatalog>(
            "Assets/_Project/Data/Upgrades/Catalogs.asset");
        if (!catalog.all.Contains(upgrade))
            catalog.all = catalog.all.Concat(new[] { upgrade }).ToArray();
        EditorUtility.SetDirty(catalog);
        // 対象2アセットだけ保存。ユーザーの別の未保存アセットは保存しない。
        AssetDatabase.SaveAssetIfDirty(upgrade);
        AssetDatabase.SaveAssetIfDirty(catalog);

        if (!AssetDatabase.CopyAsset(ReferenceScenePath, ScenePath))
            throw new InvalidOperationException("Could not copy the template scene.");
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var original = Object.FindAnyObjectByType<SwordSlashEffectGameplayTestController>();
        var originalData = new SerializedObject(original);
        var test = original.gameObject.AddComponent<SwordRevengeGameplayTestController>();
        var testData = new SerializedObject(test);
        foreach (string name in new[] { "_player", "_sword" })
            testData.FindProperty(name).objectReferenceValue =
                originalData.FindProperty(name).objectReferenceValue;
        SerializedProperty targets = originalData.FindProperty("_targets");
        SerializedProperty newTargets = testData.FindProperty("_targets");
        newTargets.arraySize = targets.arraySize;
        for (int i = 0; i < targets.arraySize; i++)
            newTargets.GetArrayElementAtIndex(i).objectReferenceValue =
                targets.GetArrayElementAtIndex(i).objectReferenceValue;
        // OpenSceneのアセット再読み込み後に取り直す。保存前の参照を持ち越さない。
        testData.FindProperty("_upgrade").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<UpgradeData>("Assets/_Project/Data/Upgrades/Revenge.asset");
        testData.FindProperty("_drain").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<UpgradeData>("Assets/_Project/Data/Upgrades/Drain.asset");
        testData.FindProperty("_catalog").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<UpgradeCatalog>("Assets/_Project/Data/Upgrades/Catalogs.asset");
        testData.ApplyModifiedPropertiesWithoutUndo();
        original.gameObject.name = "Sword Revenge Gameplay Test Controller";
        Object.DestroyImmediate(original);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[RevengeBuilder] Created " + ScenePath + "; RevengeModule has no module-owned visual.");
    }

    [MenuItem("Tools/Weapon Modules/Revenge/Align to Slash Gameplay Test")]
    public static void AlignToSlashGameplayTest()
    {
        RequireIdle();
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            throw new InvalidOperationException("Open the Revenge test scene before aligning it.");
        var targets = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<WeaponModuleTestTarget>(true))
            .ToArray();
        Scene reference = EditorSceneManager.OpenPreviewScene(ReferenceScenePath);
        try
        {
            var sources = reference.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<WeaponModuleTestTarget>(true))
                .ToArray();
            if (targets.Length != sources.Length)
                throw new InvalidOperationException("Reference and Revenge target counts differ.");
            // GameObject名を変えていても、論理的な標的名で同じ標的だけを対応付ける。
            Func<WeaponModuleTestTarget, string> key = target =>
                new SerializedObject(target).FindProperty("_targetName").stringValue;
            string[] targetKeys = targets.Select(key).ToArray();
            string[] sourceKeys = sources.Select(key).ToArray();
            if (targetKeys.Any(string.IsNullOrEmpty) || sourceKeys.Any(string.IsNullOrEmpty)
                || targetKeys.Distinct().Count() != targets.Length
                || sourceKeys.Distinct().Count() != sources.Length
                || targetKeys.Except(sourceKeys).Any())
                throw new InvalidOperationException("Reference and Revenge logical target names must match uniquely.");
            var sourceByName = sources.ToDictionary(key);
            // オブジェクトを作り直さず、シーン内参照とGUIDを保持して見た目と敵/障害物設定を揃える。
            for (int i = 0; i < targets.Length; i++)
            {
                WeaponModuleTestTarget sourceTarget = sourceByName[targetKeys[i]];
                Undo.RecordObject(targets[i].gameObject, "Align Revenge target name");
                Undo.RecordObject(targets[i].transform, "Align Revenge target pose");
                targets[i].gameObject.name = sourceTarget.gameObject.name;
                targets[i].transform.SetPositionAndRotation(sourceTarget.transform.position, sourceTarget.transform.rotation);
                targets[i].transform.localScale = sourceTarget.transform.localScale;
                var data = new SerializedObject(targets[i]);
                var sourceData = new SerializedObject(sourceTarget);
                data.FindProperty("_targetName").stringValue = sourceData.FindProperty("_targetName").stringValue;
                data.FindProperty("_maxHp").floatValue = sourceData.FindProperty("_maxHp").floatValue;
                data.FindProperty("_buildsCombo").boolValue = sourceData.FindProperty("_buildsCombo").boolValue;
                data.FindProperty("_isObstacle").boolValue = sourceData.FindProperty("_isObstacle").boolValue;
                data.ApplyModifiedProperties();
            }
            Camera camera = scene.GetRootGameObjects()
                .Single(root => root.name == "Gameplay Test Camera").GetComponent<Camera>();
            Camera sourceCamera = reference.GetRootGameObjects()
                .Single(root => root.name == "Gameplay Test Camera").GetComponent<Camera>();
            Undo.RecordObject(camera, "Align Revenge camera");
            Undo.RecordObject(camera.transform, "Align Revenge camera pose");
            // PreviewSceneへのscene/culling参照はコピーせず、見た目に必要な設定だけ揃える。
            camera.fieldOfView = sourceCamera.fieldOfView;
            camera.orthographic = sourceCamera.orthographic;
            camera.orthographicSize = sourceCamera.orthographicSize;
            camera.nearClipPlane = sourceCamera.nearClipPlane;
            camera.farClipPlane = sourceCamera.farClipPlane;
            camera.clearFlags = sourceCamera.clearFlags;
            camera.backgroundColor = sourceCamera.backgroundColor;
            camera.cullingMask = sourceCamera.cullingMask;
            camera.rect = sourceCamera.rect;
            camera.allowHDR = sourceCamera.allowHDR;
            camera.allowMSAA = sourceCamera.allowMSAA;
            camera.transform.SetPositionAndRotation(sourceCamera.transform.position, sourceCamera.transform.rotation);
            var shortcuts = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<ControllerRecordingPlaybackShortcuts>(true)).Single();
            var sourceShortcuts = reference.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<ControllerRecordingPlaybackShortcuts>(true)).Single();
            var shortcutData = new SerializedObject(shortcuts);
            shortcutData.FindProperty("_showOverlay").boolValue =
                new SerializedObject(sourceShortcuts).FindProperty("_showOverlay").boolValue;
            shortcutData.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally { EditorSceneManager.ClosePreviewScene(reference); }
        Debug.Log("[RevengeBuilder] Aligned GUI foundation, six targets and camera with " + ReferenceScenePath);
    }

    [MenuItem("Tools/Weapon Modules/Revenge/Run Verification (Play Mode)")]
    public static void RunVerification()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Enter Play Mode in the Revenge test scene first.");
        var test = Object.FindAnyObjectByType<SwordRevengeGameplayTestController>();
        if (test == null)
            throw new InvalidOperationException("Revenge test scene is not loaded.");
        test.BeginVerification();
    }

    private static void RequireIdle()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling
            || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Editor must be idle, outside Prefab Mode.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Unsaved scene: " + SceneManager.GetSceneAt(i).path);
    }
}
