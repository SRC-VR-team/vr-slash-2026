#if UNITY_EDITOR
using System.Collections;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DesktopPlay
{
    public sealed class DesktopPlayBootstrap : MonoBehaviour
    {
        public const string MainScenePath = "Assets/_Project/Scenes/Main.unity";

        private IEnumerator Start()
        {
            var main = SceneManager.GetSceneByPath(MainScenePath);
            if (!main.isLoaded)
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                    MainScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
                main = SceneManager.GetSceneByPath(MainScenePath);
            }

            if (!main.IsValid() || !main.isLoaded)
            {
                Debug.LogError($"[DesktopPlay] Mainのロードに失敗しました: {MainScenePath}", this);
                yield break;
            }
            SceneManager.SetActiveScene(main);
            gameObject.AddComponent<DesktopRigDriver>();
            gameObject.AddComponent<DesktopScreenUi>();
        }
    }
}
#endif
