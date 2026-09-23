using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class E6PreviewBuilder
{
    const string Root = "Assets/_Sandbox/Kujiraza/Effects/E-6";

    [MenuItem("Tools/Effects/Build E-6 Preview")]
    public static void Build()
    {
        Shader shader = Shader.Find("Sandbox/E6Laceration");
        if (shader == null)
            throw new System.InvalidOperationException("E-6 shader was not imported.");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var slash = new GameObject("E6 Laceration");
        var effect = slash.AddComponent<E6LacerationEffect>();
        var serialized = new SerializedObject(effect);
        serialized.FindProperty("slashShader").objectReferenceValue = shader;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        string prefabPath = Root + "/Runtime/E6_LacerationEffect.prefab";
        PrefabUtility.SaveAsPrefabAsset(slash, prefabPath);
        Object.DestroyImmediate(slash);

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath), scene);
        instance.transform.position = Vector3.zero;
        var cameraObject = new GameObject("Preview Camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 1.75f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.075f, 0.08f, 0.095f);
        camera.transform.position = new Vector3(0f, 0f, -5f);
        camera.transform.rotation = Quaternion.identity;
        var replay = new GameObject("Replay Control").AddComponent<E6ReplayButton>();
        var replayObject = new SerializedObject(replay);
        replayObject.FindProperty("effect").objectReferenceValue =
            instance.GetComponent<E6LacerationEffect>();
        replayObject.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.SaveScene(scene, Root + "/Preview/E6_LacerationPreview.unity");
        AssetDatabase.SaveAssets();
    }
}
