using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Nuko さんの Tube に、シャッターと扉の開閉アニメーションを付けた Variant（StageTube.prefab）を作り、
/// LimB のシーンと LimA のチャンクに置く。
///
///   シャッター（Plane.002 → Shutter）: 最初は上がっている。ゴールを通ると下りる（ShutterController / CrossGoal）
///   扉（Gate.L / Gate.R）             : 最初は閉じている。次のステージが始まると左右へ開く（IntersectionalGate / StartStage）
///
/// ★アニメーションは Animator の付いた物自身の位置を「絶対値」で書く。部品の元の位置は Unity が FBX を
///   読み込んだ値なので、ここで実物を読んでからクリップを作る（手で数字を書くと瞬間移動する）。
/// ★Tube.prefab は全部品が Static なので、動かす3つは Batching Static だけ外す
///   （静的バッチにまとめられると、Animator で動かしても見た目が動かない）。
/// ★何度実行しても同じ結果になる（作った物は作り直し、置いた Tube は置き直す）。
/// </summary>
public static class TubeGateBuilder
{
    private const string NukoTubePath = "Assets/_Incoming/Nuko/Prefab_Ver1/Tube.prefab";
    private const string VariantPath = "Assets/_Project/Prefabs/Stage/StageTube.prefab";
    private const string AnimationFolder = "Assets/_Project/Prefabs/Stage/Animation/Tube";

    private const string LimBScenePath = "Assets/_Sandbox/Nuko/LimB.unity";
    private const string LimAChunkPath = "Assets/_Project/Prefabs/Stage/stages/LimA.prefab";

    /// <summary>
    /// Entry から見た Tube の位置。LimB で置いてもらった位置（Entry が原点のとき (-400, 0, -0.08)）。
    /// 廊下は Entry から X 方向へ 400m で終わり、Tube の奥の扉（25m 先）が Exit（-425）に来る。
    /// </summary>
    private static readonly Vector3 TubeOffsetFromEntry = new Vector3(-400f, 0f, -0.08f);

    /// <summary>ShutterController が引くトリガー名（ShutterController.CloseTriggerId と同じ）。</summary>
    private const string ShutterTrigger = "CrossGoal";

    /// <summary>IntersectionalGate の既定のトリガー名。</summary>
    private const string GateTrigger = "StartStage";

    /// <summary>シャッターを上げておく高さ（m）。板の高さ 4.27m より少し上げて、通り道から外す。</summary>
    private const float ShutterRaise = 4.3f;

    /// <summary>シャッターが下りきるまで（秒）。前のゲートのシャッターと同じ。</summary>
    private const float ShutterCloseSeconds = 0.8333333f;

    /// <summary>扉を横へずらす距離（m）。扉の幅は約 1.55m で、枠の内側の壁まで 1.6m ある。</summary>
    private const float GateSlide = 1.6f;

    private const float GateOpenSeconds = 0.5f;

    // LimB のシーンで非表示にしてもらった部品。
    // FBX の部品は名前ではなく Unity が付けた ID で特定する（シーンの上書き設定から逆算した値）。
    private const string HiddenObjectName = "GameObject (11)";
    private const long HiddenFbxPartId = 3947851526609551283;

    [MenuItem("Tools/Stage/Tube のシャッターと扉を作って LimA・LimB に置く")]
    private static void BuildAll()
    {
        // 開いているシーンの変更を失わないよう、先に保存するか聞く（キャンセルなら何もしない）。
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            GameObject variant = BuildVariant();
            if (variant == null)
            {
                return;
            }

            PlaceInChunk(LimAChunkPath, variant);
            ReplaceInScene(LimBScenePath, variant);
            AssetDatabase.SaveAssets();
            Debug.Log($"[TubeGateBuilder] {VariantPath} を作り、LimA のチャンクと LimB のシーンに置きました。", variant);
        }
        finally
        {
            RestoreScenes(setup);
        }
    }

    // ===== Variant =====

    private static GameObject BuildVariant()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(NukoTubePath);
        if (source == null)
        {
            Debug.LogError($"[TubeGateBuilder] {NukoTubePath} が見つかりません。");
            return null;
        }

        EnsureFolder(AnimationFolder);

        // ★Prefab のインスタンスを Prefab として保存すると Variant になる。
        var tube = (GameObject)PrefabUtility.InstantiatePrefab(source);
        try
        {
            if (!SetUpShutter(tube) || !SetUpGate(tube, "Gate.L") || !SetUpGate(tube, "Gate.R"))
            {
                return null;
            }

            HideParts(tube);
            return PrefabUtility.SaveAsPrefabAsset(tube, VariantPath);
        }
        finally
        {
            Object.DestroyImmediate(tube);
        }
    }

    private static bool SetUpShutter(GameObject tube)
    {
        Transform shutter = FindChild(tube.transform, "Plane.002") ?? FindChild(tube.transform, "Shutter");
        if (shutter == null)
        {
            Debug.LogError("[TubeGateBuilder] Tube の中にシャッター（Plane.002）が見つかりません。");
            return false;
        }

        shutter.name = "Shutter";

        // Tube の「上」を、シャッターの親の座標に直してから足す（親が回転・拡大していても上に動く）。
        Vector3 down = shutter.localPosition;
        Vector3 raised = down + ToParentSpace(shutter, tube.transform, Vector3.up * ShutterRaise);

        AnimationClip open = SaveClip("TubeShutterOpen", raised, raised, 0f, loop: true);
        AnimationClip close = SaveClip("TubeShutterClose", raised, down, ShutterCloseSeconds, loop: false);
        Animator animator = AddAnimator(shutter.gameObject, SaveController("TubeShutter", ShutterTrigger, open, close));

        var controller = shutter.gameObject.AddComponent<ShutterController>();
        var so = new SerializedObject(controller);
        so.FindProperty("_animator").objectReferenceValue = animator;
        so.ApplyModifiedPropertiesWithoutUndo();

        ClearBatchingStatic(shutter.gameObject);
        return true;
    }

    /// <summary>扉を、今ある側（Tube の中心から見て +Z か -Z か）へずらして開く。</summary>
    private static bool SetUpGate(GameObject tube, string name)
    {
        Transform gate = FindChild(tube.transform, name);
        var mesh = gate != null ? gate.GetComponent<MeshFilter>() : null;
        if (mesh == null || mesh.sharedMesh == null)
        {
            Debug.LogError($"[TubeGateBuilder] Tube の中に扉（{name}）が見つかりません。");
            return false;
        }

        Vector3 center = tube.transform.InverseTransformPoint(gate.TransformPoint(mesh.sharedMesh.bounds.center));
        float side = center.z >= 0f ? 1f : -1f;

        Vector3 closed = gate.localPosition;
        Vector3 opened = closed + ToParentSpace(gate, tube.transform, new Vector3(0f, 0f, side * GateSlide));

        string id = name.Replace(".", "");
        AnimationClip idle = SaveClip($"Tube{id}Closed", closed, closed, 0f, loop: true);
        AnimationClip open = SaveClip($"Tube{id}Open", closed, opened, GateOpenSeconds, loop: false);
        AddAnimator(gate.gameObject, SaveController($"Tube{id}", GateTrigger, idle, open));

        // IntersectionalGate は Awake で自分か親の Animator を拾い、次のステージが始まると StartStage を引く。
        gate.gameObject.AddComponent<IntersectionalGate>();

        ClearBatchingStatic(gate.gameObject);
        return true;
    }

    /// <summary>LimB のシーンで非表示にしてもらった部品を、同じく非表示にする。</summary>
    private static void HideParts(GameObject tube)
    {
        foreach (Transform t in tube.GetComponentsInChildren<Transform>(true))
        {
            bool hide = t.name == HiddenObjectName;
            GameObject original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
            if (
                !hide
                && original != null
                && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out string _, out long id)
            )
            {
                hide = id == HiddenFbxPartId;
            }

            if (hide)
            {
                t.gameObject.SetActive(false);
                Debug.Log($"[TubeGateBuilder] {t.name} を非表示にしました。");
            }
        }
    }

    // ===== 置き場所 =====

    /// <summary>チャンクの Prefab の中に、Entry から TubeOffsetFromEntry の位置で置き、StageGoal につなぐ。</summary>
    private static void PlaceInChunk(string chunkPath, GameObject variant)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(chunkPath);
        try
        {
            var chunk = root.GetComponent<StageChunk>();
            if (chunk == null || chunk.Entry == null)
            {
                Debug.LogError($"[TubeGateBuilder] {chunkPath} に StageChunk か Entry がありません。");
                return;
            }

            RemoveTubes(root.transform, variant);

            Transform entry = chunk.Entry;
            var tube = (GameObject)PrefabUtility.InstantiatePrefab(variant, root.transform);
            tube.transform.SetPositionAndRotation(
                entry.position + entry.rotation * TubeOffsetFromEntry,
                entry.rotation
            );

            ConnectGoals(root.GetComponentsInChildren<StageGoal>(true), tube);
            PrefabUtility.SaveAsPrefabAsset(root, chunkPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>シーンに置いてある Nuko さんの Tube を、同じ位置のまま Variant に差し替え、StageGoal につなぐ。</summary>
    private static void ReplaceInScene(string scenePath, GameObject variant)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        GameObject tube = null;

        foreach (GameObject old in FindTubeInstances(scene, variant))
        {
            Transform t = old.transform;
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(variant, t.parent);
            if (placed.scene != scene)
            {
                SceneManager.MoveGameObjectToScene(placed, scene);
            }

            placed.transform.SetSiblingIndex(t.GetSiblingIndex());
            placed.transform.SetLocalPositionAndRotation(t.localPosition, t.localRotation);
            placed.transform.localScale = t.localScale;
            Object.DestroyImmediate(old);
            tube = placed;
        }

        if (tube == null)
        {
            Debug.LogWarning($"[TubeGateBuilder] {scenePath} に Tube がありません。シーンは変えていません。");
            return;
        }

        ConnectGoals(Object.FindObjectsByType<StageGoal>(FindObjectsInactive.Include, FindObjectsSortMode.None), tube);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void ConnectGoals(StageGoal[] goals, GameObject tube)
    {
        var shutter = tube.GetComponentInChildren<ShutterController>(true);
        foreach (StageGoal goal in goals)
        {
            var so = new SerializedObject(goal);
            so.FindProperty("_shutter").objectReferenceValue = shutter;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        if (goals.Length == 0)
        {
            Debug.LogWarning("[TubeGateBuilder] StageGoal が見つからないので、シャッターをつないでいません。");
        }
    }

    /// <summary>前に置いた Tube（Nuko さんの元の物か Variant）を消す。置き直すため。</summary>
    private static void RemoveTubes(Transform root, GameObject variant)
    {
        var nukoTube = AssetDatabase.LoadAssetAtPath<GameObject>(NukoTubePath);
        for (int i = root.childCount - 1; i >= 0; i--)
        {
            GameObject child = root.GetChild(i).gameObject;
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(child);
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(child) && (source == variant || source == nukoTube))
            {
                Object.DestroyImmediate(child);
            }
        }
    }

    private static System.Collections.Generic.List<GameObject> FindTubeInstances(Scene scene, GameObject variant)
    {
        var nukoTube = AssetDatabase.LoadAssetAtPath<GameObject>(NukoTubePath);
        var found = new System.Collections.Generic.List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject go = t.gameObject;
                if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go))
                {
                    continue;
                }

                GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(go);
                if (source == variant || source == nukoTube)
                {
                    found.Add(go);
                }
            }
        }

        return found;
    }

    // ===== アニメーション =====

    /// <summary>
    /// 位置を from → to へ動かすクリップ。seconds が 0 なら to に置いたままの1コマ。
    /// ★x・y・z の3本を必ず書く（1本だけだと、残りの軸が 0 に飛ぶことがある）。
    /// ★同じ名前のクリップがあれば中身だけ書き換える（参照している Controller を壊さない）。
    /// </summary>
    private static AnimationClip SaveClip(string name, Vector3 from, Vector3 to, float seconds, bool loop)
    {
        string path = $"{AnimationFolder}/{name}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, path);
        }
        else
        {
            clip.ClearCurves();
        }

        clip.frameRate = 60f;
        string[] axes = { "x", "y", "z" };
        for (int i = 0; i < 3; i++)
        {
            AnimationCurve curve =
                seconds > 0f
                    ? AnimationCurve.EaseInOut(0f, from[i], seconds, to[i])
                    : new AnimationCurve(new Keyframe(0f, to[i]));
            AnimationUtility.SetEditorCurve(
                clip,
                EditorCurveBinding.FloatCurve("", typeof(Transform), "m_LocalPosition." + axes[i]),
                curve
            );
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    /// <summary>
    /// 「待機 → (トリガー) → 動作」の2状態だけの Controller。動作のクリップはループしないので、
    /// 最後のコマで止まったまま（開いた扉・下りたシャッターのまま）になる。
    /// </summary>
    private static AnimatorController SaveController(
        string name,
        string trigger,
        AnimationClip idle,
        AnimationClip action
    )
    {
        string path = $"{AnimationFolder}/{name}.controller";
        AssetDatabase.DeleteAsset(path);
        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idleState = machine.AddState(idle.name);
        idleState.motion = idle;
        AnimatorState actionState = machine.AddState(action.name);
        actionState.motion = action;
        machine.defaultState = idleState;

        AnimatorStateTransition transition = idleState.AddTransition(actionState);
        transition.hasExitTime = false;
        transition.duration = 0f;
        transition.AddCondition(AnimatorConditionMode.If, 0f, trigger);
        return controller;
    }

    private static Animator AddAnimator(GameObject target, RuntimeAnimatorController controller)
    {
        var animator = target.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        return animator;
    }

    // ===== 小物 =====

    /// <summary>Tube の座標での移動量を、部品の親の座標での移動量に直す。</summary>
    private static Vector3 ToParentSpace(Transform part, Transform tube, Vector3 tubeVector)
    {
        Vector3 world = tube.TransformVector(tubeVector);
        return part.parent != null ? part.parent.InverseTransformVector(world) : world;
    }

    private static void ClearBatchingStatic(GameObject target)
    {
        StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(target);
        GameObjectUtility.SetStaticEditorFlags(target, flags & ~StaticEditorFlags.BatchingStatic);
    }

    private static Transform FindChild(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == name)
            {
                return t;
            }
        }

        return null;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder))
        {
            return;
        }

        string parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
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
                return;
            }
        }

        EditorSceneManager.RestoreSceneManagerSetup(setup);
    }
}
