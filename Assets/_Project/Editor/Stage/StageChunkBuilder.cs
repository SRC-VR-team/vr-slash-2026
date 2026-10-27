using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

/// <summary>
/// Nuko さんのステージモデル（Prefab_Ver1）に、既存チャンクの「経路・Entry/Exit・湧き位置・ゲート」を
/// 載せ替えて、新しいチャンク Prefab を作る。開いているシーンに組み立ててから保存する。
///
/// ★Prefab の YAML を手で合成すると参照（fileID）が壊れやすいので、Unity に組み立てさせる。
/// ★手本チャンクの子は「手本のモデル（FBX）の原点」からの位置で置かれている。
///   新しいモデルの中の FBX の原点に手本のルートを重ねれば、同じ廊下の同じ位置に載る
///   （1006 版と 1016 版の LimB は、どちらも X = 0 → -400 に廊下が延び、床は Y = 0）。
/// ★できたチャンクは、ルートの原点に Entry が来るように詰め直す（StageStreamer はルートを
///   前の Exit に置くため）。ルートは非アクティブで保存する（StageChunk の約束）。
/// </summary>
public static class StageChunkBuilder
{
    private const string OutputFolder = "Assets/_Project/Prefabs/Stage/Stages";

    [MenuItem("Tools/Stage/LimB のチャンクを組み立てる（手本：StageChunkB）")]
    private static void BuildLimB()
    {
        Build(
            "Assets/_Incoming/Nuko/Prefab_Ver1/LimB.prefab",
            "Assets/_Project/Prefabs/Stage/StageChunkB.prefab",
            OutputFolder + "/LimB.prefab"
        );
    }

    public static void Build(string modelPath, string templatePath, string outputPath)
    {
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        var templateAsset = AssetDatabase.LoadAssetAtPath<GameObject>(templatePath);
        if (modelAsset == null || templateAsset == null || templateAsset.GetComponent<StageChunk>() == null)
        {
            Debug.LogError($"[StageChunkBuilder] {modelPath} か {templatePath}（StageChunk 付き）が見つかりません。");
            return;
        }

        string sceneName = EditorSceneManager.GetActiveScene().name;
        if (
            sceneName != "BuildStageScene"
            && !EditorUtility.DisplayDialog(
                "チャンクの組み立て",
                $"今開いているシーンは「{sceneName}」です。このシーンに組み立てますか？",
                "組み立てる",
                "やめる"
            )
        )
        {
            return;
        }

        if (
            File.Exists(outputPath)
            && !EditorUtility.DisplayDialog(
                "チャンクの組み立て",
                $"{outputPath} は既にあります。上書きしますか？",
                "上書き",
                "やめる"
            )
        )
        {
            return;
        }

        Undo.SetCurrentGroupName("Build stage chunk");
        int undoGroup = Undo.GetCurrentGroup();

        // ① モデルを置き、外側だけ外して普通の GameObject にする（中の FBX などは入れ子の Prefab のまま）。
        var root = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
        Undo.RegisterCreatedObjectUndo(root, "Build stage chunk");
        PrefabUtility.UnpackPrefabInstance(
            root,
            PrefabUnpackMode.OutermostRoot,
            InteractionMode.AutomatedAction
        );
        root.name = Path.GetFileNameWithoutExtension(outputPath);

        Transform model = FindModel(root.transform);
        if (model == null)
        {
            Debug.LogError($"[StageChunkBuilder] {modelPath} の中にモデル（FBX）の入れ子が見つかりません。");
            Undo.RevertAllDownToGroup(undoGroup);
            return;
        }

        // ② 手本を置き、モデルの原点に重ねる。
        var template = (GameObject)PrefabUtility.InstantiatePrefab(templateAsset);
        Undo.RegisterCreatedObjectUndo(template, "Build stage chunk");
        template.transform.SetPositionAndRotation(model.position, model.rotation);

        // ③ 載せ替える子を、外す前に見分けておく。手本のモデル（FBX）由来の子は置いていく。
        string templateModelPath = AssetDatabase.GetAssetPath(
            PrefabUtility.GetCorrespondingObjectFromOriginalSource(template)
        );
        var logic = new List<Transform>();
        foreach (Transform child in template.transform)
        {
            Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(child.gameObject);
            if (source == null || AssetDatabase.GetAssetPath(source) != templateModelPath)
            {
                logic.Add(child);
            }
        }

        // 外側を全部外す（手本はモデルのバリアントなので 2 段ある）。Gate2 などの入れ子はそのまま。
        while (PrefabUtility.IsOutermostPrefabInstanceRoot(template))
        {
            PrefabUtility.UnpackPrefabInstance(
                template,
                PrefabUnpackMode.OutermostRoot,
                InteractionMode.AutomatedAction
            );
        }

        foreach (Transform child in logic)
        {
            Undo.SetTransformParent(child, root.transform, "Build stage chunk");
        }

        // ④ ルートの部品（StageChunk・ShipPath）を写す。参照先は今移した子そのものなので、そのまま繋がる。
        foreach (MonoBehaviour component in template.GetComponents<MonoBehaviour>())
        {
            if (component is StageChunk || component is ShipPath)
            {
                ComponentUtility.CopyComponent(component);
                ComponentUtility.PasteComponentAsNew(root);
            }
        }

        Undo.DestroyObjectImmediate(template);

        // ⑤ Entry がルートの原点に来るように詰め直す（子の見た目の位置は動かさない）。
        StageChunk chunk = root.GetComponent<StageChunk>();
        if (chunk.Entry != null)
        {
            if (Quaternion.Angle(chunk.Entry.rotation, root.transform.rotation) > 0.01f)
            {
                Debug.LogWarning(
                    "[StageChunkBuilder] Entry がルートと同じ向きではありません。繋いだときに回って見えます。",
                    chunk.Entry
                );
            }

            var children = new List<Transform>();
            var poses = new List<Pose>();
            foreach (Transform child in root.transform)
            {
                children.Add(child);
                poses.Add(new Pose(child.position, child.rotation));
            }

            Undo.RecordObject(root.transform, "Build stage chunk");
            root.transform.position = chunk.Entry.position;
            for (int i = 0; i < children.Count; i++)
            {
                Undo.RecordObject(children[i], "Build stage chunk");
                children[i].SetPositionAndRotation(poses[i].position, poses[i].rotation);
            }
        }

        // ⑥ ルートを非アクティブにして保存し、シーン上だけ表示に戻す。
        if (!AssetDatabase.IsValidFolder(OutputFolder))
        {
            AssetDatabase.CreateFolder(Path.GetDirectoryName(OutputFolder).Replace('\\', '/'), Path.GetFileName(OutputFolder));
        }

        root.SetActive(false);
        GameObject saved = PrefabUtility.SaveAsPrefabAssetAndConnect(
            root,
            outputPath,
            InteractionMode.UserAction,
            out bool success
        );
        root.SetActive(true);
        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(root.scene);

        if (!success)
        {
            Debug.LogError($"[StageChunkBuilder] {outputPath} の保存に失敗しました。");
            return;
        }

        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(saved);
        Debug.Log(
            $"[StageChunkBuilder] {outputPath} を作りました。"
                + $" Entry {Local(root, chunk.Entry)} / Exit {Local(root, chunk.Exit)}"
                + $" / 載せ替えた子 {logic.Count} 個。シーン上で経路と廊下が合っているか確認してください。",
            saved
        );
    }

    /// <summary>直下の子のうち、モデル（FBX）の Prefab の入れ子になっているもの。</summary>
    private static Transform FindModel(Transform root)
    {
        foreach (Transform child in root)
        {
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject))
            {
                continue;
            }

            Object source = PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject);
            if (source != null && PrefabUtility.GetPrefabAssetType(source) == PrefabAssetType.Model)
            {
                return child;
            }
        }

        return null;
    }

    private static string Local(GameObject root, Transform target)
    {
        return target != null ? root.transform.InverseTransformPoint(target.position).ToString("F1") : "未設定";
    }
}
