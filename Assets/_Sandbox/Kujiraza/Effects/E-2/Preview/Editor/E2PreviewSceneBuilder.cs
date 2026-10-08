using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class E2PreviewSceneBuilder
{
    const string Root = "Assets/_Sandbox/Kujiraza/Effects/E-2";

    [MenuItem("Tools/Effects/E-2/Create Preview Scene")]
    public static void Create()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Project/Prefabs/Effects/Slash/EnhancedSlashEffect.prefab");
        if (prefab == null)
            throw new System.InvalidOperationException("E-2 prefab has not been imported.");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cameraObject = new GameObject("Preview Camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.018f, 0.023f, 0.045f);
        camera.orthographic = true;
        camera.orthographicSize = 1.65f;
        cameraObject.transform.position = new Vector3(0, 0, -5);
        cameraObject.transform.rotation = Quaternion.identity;
        var slash = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        slash.transform.position = Vector3.zero;
        slash.AddComponent<E2EnhancedSlashPreview>();
        new GameObject("Replay Control").AddComponent<EffectPreviewReplayButton>();
        EditorSceneManager.SaveScene(scene, Root + "/Preview/E2EnhancedSlashPreview.unity");
    }
}
