#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Prefab の初期組み立てをメニューから行う補助ツール（個人用）。
///
/// 手で階層を作って参照をドラッグする作業を1回に減らすためのもので、ゲーム本体には含まれない。
/// ★見た目は全部「仮の板」。位置・大きさ・色はエディタで調整する前提。
/// ★既に同じパスに Prefab があるときは何もしない（作りかけを壊さないため）。
///
/// 使い終わったらこのファイルごと消してよい。
/// </summary>
public static class PrefabSetupTools
{
    private const string ObstaclePath = "Assets/_Project/Prefabs/Stage/Obstacle_Crate.prefab";
    private const string DockPath = "Assets/_Project/Prefabs/UI/DockPanel.prefab";
    private const string GameOverPath = "Assets/_Project/Prefabs/UI/GameOverPanel.prefab";

    // ------------------------------------------------------------------
    // #59 障害物
    // ------------------------------------------------------------------
    [MenuItem("Tools/VR2026/セットアップ/Obstacle_Crate を作る")]
    public static void CreateObstacle()
    {
        if (Exists(ObstaclePath))
        {
            return;
        }

        GameObject root = new GameObject("Obstacle_Crate");

        // ★これが無いと OnTriggerEnter がルートに届かない。
        //   トリガーの通知は Collider を持つ子（PassZone）に行くので、
        //   Rigidbody でルートに紐付ける必要がある。
        Rigidbody rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        Obstacle obstacle = root.AddComponent<Obstacle>();

        // 実体の Collider（武器の Raycast が当たる）
        GameObject hitBox = new GameObject("HitBox");
        hitBox.transform.SetParent(root.transform, false);
        hitBox.layer = SafeLayer("Damageable");
        BoxCollider hitCollider = hitBox.AddComponent<BoxCollider>();
        hitCollider.size = Vector3.one;

        // 船が通る空間。★薄いとフレーム間ですり抜けるので、経路方向に厚くする
        GameObject passZone = new GameObject("PassZone");
        passZone.transform.SetParent(root.transform, false);
        passZone.layer = SafeLayer("StageTrigger");
        BoxCollider passCollider = passZone.AddComponent<BoxCollider>();
        passCollider.isTrigger = true;
        passCollider.size = new Vector3(3f, 3f, 2.5f);

        GameObject model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);

        GameObject intact = CreateBox("Intact", model.transform, Vector3.one, false);
        GameObject broken = CreateBox("Broken", model.transform, new Vector3(1.1f, 0.2f, 1.1f), false);
        broken.transform.localPosition = new Vector3(0f, -0.4f, 0f);
        broken.SetActive(false);

        SetRef(obstacle, "_hitBox", hitCollider);
        SetRef(obstacle, "_passZone", passCollider);
        SetRef(obstacle, "_intactModel", intact);
        SetRef(obstacle, "_brokenModel", broken);

        Save(root, ObstaclePath);
    }

    // ------------------------------------------------------------------
    // #54 Dock の操作パネル
    // ------------------------------------------------------------------
    [MenuItem("Tools/VR2026/セットアップ/DockPanel を作る")]
    public static void CreateDockPanel()
    {
        if (Exists(DockPath))
        {
            return;
        }

        GameObject root = new GameObject("DockPanel");
        DockPanel panel = root.AddComponent<DockPanel>();

        // ★ここを出し入れする。スクリプトが載るルートは常にアクティブのまま。
        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);

        CreateBox("Board", visual.transform, new Vector3(1.2f, 0.8f, 0.05f), false);

        DockButton start = CreateDockButton(
            visual.transform,
            "StartButton",
            "スタート",
            new Vector3(0f, 0.15f, -0.04f),
            panel,
            DockButton.DockAction.StartGame
        );

        DockButton config = CreateDockButton(
            visual.transform,
            "ConfigButton",
            "コンフィグ",
            new Vector3(0f, -0.15f, -0.04f),
            panel,
            DockButton.DockAction.Config
        );

        SetRef(panel, "_visualRoot", visual);
        SetRefArray(panel, "_buttons", new Object[] { start, config });

        Save(root, DockPath);
    }

    // ------------------------------------------------------------------
    // #54 ゲームオーバー表示
    // ------------------------------------------------------------------
    [MenuItem("Tools/VR2026/セットアップ/GameOverPanel を作る")]
    public static void CreateGameOverPanel()
    {
        if (Exists(GameOverPath))
        {
            return;
        }

        GameObject root = new GameObject("GameOverPanel");
        GameOverPanel panel = root.AddComponent<GameOverPanel>();

        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);

        CreateBox("Board", visual.transform, new Vector3(1.4f, 0.6f, 0.05f), false);

        CreateLabel(visual.transform, "Message", "GAME OVER", new Vector3(0f, 0f, -0.04f), 0.5f);

        // M1 では出さない。接続先（RequestContinue）は確定済みなので、後から有効化するだけ。
        GameObject continueButton = CreateBox(
            "ContinueButton",
            visual.transform,
            new Vector3(0.5f, 0.18f, 0.06f),
            true
        );
        continueButton.transform.localPosition = new Vector3(0f, -0.35f, -0.04f);
        continueButton.SetActive(false);

        SetRef(panel, "_visualRoot", visual);
        SetRef(panel, "_continueButton", continueButton);

        Save(root, GameOverPath);
    }

    // ------------------------------------------------------------------
    // 部品
    // ------------------------------------------------------------------
    private static DockButton CreateDockButton(
        Transform parent,
        string name,
        string label,
        Vector3 localPosition,
        DockPanel panel,
        DockButton.DockAction action
    )
    {
        // ★ボタンだけは Collider を残す。VrPointer（#42）がここに当てる。
        GameObject go = CreateBox(name, parent, new Vector3(0.6f, 0.2f, 0.06f), true);
        go.transform.localPosition = localPosition;
        go.layer = SafeLayer("UI");

        DockButton button = go.AddComponent<DockButton>();
        SetRef(button, "_panel", panel);
        SetRef(button, "_frame", go.GetComponent<Renderer>());
        SetEnum(button, "_action", (int)action);

        // 親が 0.6 × 0.2 に潰れているので、子は相対サイズで置く。
        CreateLabel(go.transform, "Label", label, new Vector3(0f, 0f, -0.55f), 1.2f);

        return button;
    }

    /// <summary>Canvas 不要の 3D 版 TextMeshPro を置く。</summary>
    private static TextMeshPro CreateLabel(
        Transform parent,
        string name,
        string text,
        Vector3 localPosition,
        float fontSize
    )
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.rectTransform.sizeDelta = new Vector2(2f, 0.6f);

        return tmp;
    }

    /// <summary>
    /// 仮の板。keepCollider が false なら、プリミティブに付いてくる BoxCollider を消す
    /// （背板や見た目にポインタが当たると、ボタンより手前で拾ってしまう）。
    /// </summary>
    private static GameObject CreateBox(
        string name,
        Transform parent,
        Vector3 scale,
        bool keepCollider
    )
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localScale = scale;

        if (!keepCollider)
        {
            Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        return go;
    }

    private static int SafeLayer(string name)
    {
        int layer = LayerMask.NameToLayer(name);
        if (layer < 0)
        {
            Debug.LogWarning(
                "[PrefabSetupTools] レイヤーがありません: "
                    + name
                    + " → Default のままにします。ProjectSettings > Tags and Layers で追加してください。"
            );
            return 0;
        }

        return layer;
    }

    /// <summary>private な [SerializeField] にも入れられるよう SerializedObject 経由で書く。</summary>
    private static void SetRef(Object target, string field, Object value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null)
        {
            Debug.LogWarning("[PrefabSetupTools] フィールドが見つかりません: " + field);
            return;
        }

        prop.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetRefArray(Object target, string field, Object[] values)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null)
        {
            Debug.LogWarning("[PrefabSetupTools] フィールドが見つかりません: " + field);
            return;
        }

        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetEnum(Object target, string field, int value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null)
        {
            return;
        }

        prop.enumValueIndex = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static bool Exists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            return false;
        }

        Debug.LogWarning(
            "[PrefabSetupTools] 既に存在するので何もしません: "
                + path
                + " 　作り直したいなら先に削除してください。"
        );
        return true;
    }

    private static void Save(GameObject root, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        AssetDatabase.Refresh();
        Debug.Log("[PrefabSetupTools] 作成しました: " + path);
    }
}
#endif
