#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DesktopPlay
{
    public static class DesktopPlaySceneBuilder
    {
        public const string ScenePath = "Assets/_Sandbox/Kujiraza/DesktopPlay/DesktopPlay.unity";

        [MenuItem("Tools/Desktop Play/Create Bootstrap Scene")]
        public static void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
                || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Stop Play/compilation and close Prefab Stage first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("An open scene has unsaved changes.");
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                throw new InvalidOperationException("DesktopPlay already exists; it will not be overwritten.");

            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                var bootstrap = new GameObject("Desktop Play Bootstrap", typeof(DesktopPlayBootstrap));
                SceneManager.MoveGameObjectToScene(bootstrap, scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException("Could not save DesktopPlay.");
                Debug.Assert(scene.GetRootGameObjects().Length == 1
                    && scene.GetRootGameObjects()[0].GetComponent<DesktopPlayBootstrap>() != null,
                    "DesktopPlay must contain only the bootstrap.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                SceneManager.SetActiveScene(previous);
            }
        }
    }
}
#endif
