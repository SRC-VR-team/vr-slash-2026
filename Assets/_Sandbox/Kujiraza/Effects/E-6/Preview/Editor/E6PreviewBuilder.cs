using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class E6PreviewBuilder
{
    const string Root = "Assets/_Sandbox/Kujiraza/Effects/E-6";
    const string ProductionPrefabPath =
        "Assets/_Project/Prefabs/Effects/Enemy/LacerationEffect.prefab";

    [MenuItem("Tools/Effects/Build E-6 Preview")]
    public static void Build()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProductionPrefabPath);
        if (prefab == null)
            throw new System.InvalidOperationException("Production LacerationEffect prefab was not imported.");

        Scene activeScene = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.transform.position = Vector3.zero;
            var cameraObject = new GameObject("Preview Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 1.75f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.075f, 0.08f, 0.095f);
            camera.transform.position = new Vector3(0f, 0f, -5f);
            camera.transform.rotation = Quaternion.identity;
            var replayObject = new GameObject("Replay Control");
            SceneManager.MoveGameObjectToScene(replayObject, scene);
            replayObject.AddComponent<EffectPreviewReplayButton>().name =
                nameof(EffectPreviewReplayButton);
            EditorSceneManager.SaveScene(scene, Root + "/Preview/E6_LacerationPreview.unity");
            AssetDatabase.SaveAssets();
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            if (activeScene.IsValid())
                SceneManager.SetActiveScene(activeScene);
        }
    }
}
