using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Nuko さんのステージのシーンに置いたカメラの映像を撮って、リザルト画面の各カードの真ん中に入れる。
///
/// ★シーンごとにベイクしたライトマップを使うので、シーンを1つずつ開いてから撮る。
///   撮り終わったら、実行前に開いていたシーンに戻す。
/// ★画像の縦横比は ResultBoard の枠（_screenshotSize）に合わせる。カメラの縦の画角はそのままなので、
///   Game ビューより横が少し広く写ることがある（Game ビューを同じ縦横比にすれば同じ絵になる）。
/// ★カメラを動かしたら、もう一度実行すれば撮り直せる（同じファイルに上書きする）。
/// </summary>
public static class StageSnapshotTaker
{
    /// <summary>リザルトのカードの順（ステージ1から）。</summary>
    private static readonly string[] StageScenes =
    {
        "Assets/_Sandbox/Nuko/LimA.unity",
        "Assets/_Sandbox/Nuko/LimB.unity",
        "Assets/_Sandbox/Nuko/LimC.unity",
        "Assets/_Sandbox/Nuko/Fierce.unity",
    };

    /// <summary>撮影用に置いたカメラの名前。見つからなければシーンの最初のカメラを使う。</summary>
    private const string CameraName = "Camera";

    private const string OutputFolder = "Assets/_Project/Textures/UI/Result";
    private const string ResultBoardPath = "Assets/_Project/Prefabs/UI/ResultBoard.prefab";

    /// <summary>
    /// 撮る画像の横幅（px）。縦は枠の縦横比から決める。
    /// Quest では枠が 250px ほどにしか映らないので、これで十分足りる。
    /// </summary>
    private const int Width = 1024;

    [MenuItem("Tools/UI/ステージのスナップショットを撮ってリザルトに入れる")]
    private static void TakeAll()
    {
        var board = AssetDatabase.LoadAssetAtPath<ResultBoard>(ResultBoardPath);
        if (board == null)
        {
            Debug.LogError($"[StageSnapshotTaker] {ResultBoardPath} がありません。先にリザルトを組み立ててください。");
            return;
        }

        // 開いているシーンの変更を失わないよう、先に保存するか聞く（キャンセルなら何もしない）。
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        var boardObject = new SerializedObject(board);
        Vector2 frame = boardObject.FindProperty("_screenshotSize").vector2Value;
        int height = Mathf.Max(1, Mathf.RoundToInt(Width * frame.y / frame.x));

        if (!AssetDatabase.IsValidFolder(OutputFolder))
        {
            AssetDatabase.CreateFolder(Path.GetDirectoryName(OutputFolder).Replace('\\', '/'), Path.GetFileName(OutputFolder));
        }

        var outputs = new string[StageScenes.Length];
        SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
        bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
        try
        {
            // ★まだコンパイルされていないシェーダーが、水色の仮の色のまま写らないようにする。
            ShaderUtil.allowAsyncCompilation = false;

            for (int i = 0; i < StageScenes.Length; i++)
            {
                string scenePath = StageScenes[i];
                EditorUtility.DisplayProgressBar("ステージのスナップショット", scenePath, (float)i / StageScenes.Length);

                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                Camera camera = FindCamera();
                if (camera == null)
                {
                    Debug.LogError($"[StageSnapshotTaker] {scenePath} にカメラが見つかりません。");
                    continue;
                }

                string output = $"{OutputFolder}/Stage{i + 1}_{Path.GetFileNameWithoutExtension(scenePath)}.png";
                Capture(camera, Width, height, output);
                outputs[i] = output;
            }
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            EditorUtility.ClearProgressBar();
            RestoreScenes(setup);
        }

        var sprites = new Sprite[StageScenes.Length];
        for (int i = 0; i < outputs.Length; i++)
        {
            if (outputs[i] != null)
            {
                sprites[i] = ImportAsSprite(outputs[i], Width / frame.x);
            }
        }

        // シーンの開き直しと画像の読み込みを挟んだので、Prefab を読み直してから書く。
        board = AssetDatabase.LoadAssetAtPath<ResultBoard>(ResultBoardPath);
        boardObject = new SerializedObject(board);

        // ★撮れなかったステージは、前に入れた画像を残す（空で上書きしない）。
        SerializedProperty screenshots = boardObject.FindProperty("_screenshots");
        SerializedProperty frames = boardObject.FindProperty("_screenshotFrames");
        if (screenshots.arraySize < sprites.Length)
        {
            screenshots.arraySize = sprites.Length;
        }

        for (int i = 0; i < sprites.Length; i++)
        {
            if (sprites[i] == null)
            {
                continue;
            }

            screenshots.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];

            // 枠にも入れておく。実行中は ResultBoard が入れ直すが、Prefab を開いたときにも絵が見えるように。
            if (
                i < frames.arraySize
                && frames.GetArrayElementAtIndex(i).objectReferenceValue is SpriteRenderer renderer
            )
            {
                var rendererObject = new SerializedObject(renderer);
                rendererObject.FindProperty("m_Sprite").objectReferenceValue = sprites[i];
                rendererObject.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        boardObject.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SavePrefabAsset(board.gameObject);

        Debug.Log($"[StageSnapshotTaker] {OutputFolder} に撮って、ResultBoard の _screenshots に入れました。", board);
    }

    private static Camera FindCamera()
    {
        Camera[] cameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
        foreach (Camera camera in cameras)
        {
            if (camera.name == CameraName)
            {
                return camera;
            }
        }

        return cameras.Length > 0 ? cameras[0] : null;
    }

    private static void Capture(Camera camera, int width, int height, string path)
    {
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        target.Create();
        RenderTexture previousActive = RenderTexture.active;
        try
        {
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(camera, request))
            {
                RenderPipeline.SubmitRenderRequest(camera, request);
            }
            else
            {
                RenderTexture previousTarget = camera.targetTexture;
                camera.targetTexture = target;
                camera.Render();
                camera.targetTexture = previousTarget;
            }

            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);

            // 空など何も描かれていない所は透明になるので、全部不透明にそろえる。
            Color32[] pixels = texture.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i].a = 255;
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }
        finally
        {
            RenderTexture.active = previousActive;
            target.Release();
            Object.DestroyImmediate(target);
        }
    }

    /// <summary>
    /// ★Pixels Per Unit を「画像の横幅 ÷ 枠の横幅」にして、そのままの大きさで枠にぴったり収める。
    ///   既定の 100 のままだと 1024px の画像が幅 10m になり、Prefab に置くと板からはみ出す。
    /// </summary>
    private static Sprite ImportAsSprite(string path, float pixelsPerUnit)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            return null;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = false;
        importer.spritePixelsPerUnit = pixelsPerUnit;

        // 遠くで小さく見るので、ミップマップを付けてちらつきを抑える。
        importer.mipmapEnabled = true;
        importer.maxTextureSize = Width;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>実行前に開いていたシーンに戻す。保存されていないシーン（Untitled）は戻せないので諦める。</summary>
    private static void RestoreScenes(SceneSetup[] setup)
    {
        if (setup == null || setup.Length == 0)
        {
            return;
        }

        foreach (SceneSetup scene in setup)
        {
            if (string.IsNullOrEmpty(scene.path))
            {
                Debug.LogWarning("[StageSnapshotTaker] 保存されていないシーンが開いていたので、元のシーンには戻していません。");
                return;
            }
        }

        EditorSceneManager.RestoreSceneManagerSetup(setup);
    }
}
