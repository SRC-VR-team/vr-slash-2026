using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Zawa さんの素材から、リザルト画面（ResultBoard）と操作説明（ActionGuide）を組み立てる。
///   ①素材の画像を Sprite として読み込む設定にする
///   ②ResultBoard.prefab を作り、PassthroughPanel.prefab の板（Visual）の「ゲームに戻る」ボタンの上に入れる
///   ③HudPanel.prefab の HP の Console（HPEXPInfo）の下に ActionGuide を足す
///
/// ★Prefab の YAML を手で書くと参照（fileID）が壊れやすいので、Unity に組み立てさせる。
/// ★何度実行しても同じ結果になる（前に作った物は消して作り直す）。
///   位置や大きさを Prefab 上で手直ししたら、もう実行しないこと（手直しが消える）。
/// ★位置は素材の画像を測った値。画像の左上を (0, 0)、右下を (1, 1) とした割合で持つ。
/// </summary>
public static class ResultAndGuideBuilder
{
    private const string ZawaRoot = "Assets/_Sandbox/Zawa/Assets/";
    private const string ResultPlanePath = ZawaRoot + "result/result_plane.png";
    private const string GunImagePath = ZawaRoot + "action_image/gun_actionImage.png";
    private const string SlashImagePath = ZawaRoot + "action_image/sword_actionImage.png";
    private const string ChargeImagePath = ZawaRoot + "action_image/sword_actionImage_charge.png";

    private const string ResultBoardPath = "Assets/_Project/Prefabs/UI/ResultBoard.prefab";
    private const string PassthroughPanelPath = "Assets/_Project/Prefabs/UI/PassthroughPanel.prefab";

    /// <summary>以前はリザルトをここの直下に置いていた。残っていたら外す。</summary>
    private const string UIManagerPath = "Assets/_Project/Prefabs/UI/UIManager.prefab";

    private const string HudPanelPath = "Assets/_Project/Prefabs/UI/HudPanel.prefab";

    /// <summary>HUD の他の板と同じ、_Color で色を掛けられる Sprite 用マテリアル。</summary>
    private const string SpriteMaterialPath = "Assets/_Project/Materials/UIBackground.mat";

    /// <summary>字体はスコアボードの数字と同じものを使う。</summary>
    private const string FontSourcePath = "Assets/_Project/Prefabs/UI/ScoreBoardRow.prefab";

    // ===== リザルト画面（result_plane.png を測った値）=====

    /// <summary>板の横幅（ResultBoard の中の長さ）。PassthroughPanel に入れるときに ResultBoardScale 倍する。</summary>
    private const float BoardWidth = 1.2f;

    /// <summary>
    /// PassthroughPanel は HUD と同じ位置（目の前 0.74m）に出るので、半分に縮めて幅 0.6m にする
    /// （視界の 4 割ほど）。
    /// </summary>
    private const float ResultBoardScale = 0.5f;

    /// <summary>「ゲームに戻る」ボタンの板の上端と、リザルトの下端のすき間（m）。</summary>
    private const float ResultBoardGap = 0.03f;

    /// <summary>ステージのカードの左端。</summary>
    private static readonly float[] CardLeft = { 0.0013f, 0.2583f, 0.5152f, 0.7722f };

    // カードの左端から見た位置。撃破数は「kill」の行の下線の上に右寄せで出す。
    private const float KillCenterU = 0.163f;
    private const float KillWidthU = 0.11f;
    private const float KillV = 0.585f;

    // スクリーンショットは見出しの線（v 0.3285）と kill の上の線（v 0.5364）の間。
    private const float ShotCenterU = 0.113f;
    private const float ShotWidthU = 0.205f;
    private const float ShotV = 0.4325f;
    private const float ShotHeightV = 0.19f;

    // 総合結果。数字は「kill」「score」の文字の右に左寄せで出す。
    private const float TotalKillsLeftU = 0.565f;
    private const float TotalKillsWidthU = 0.085f;
    private const float TotalScoreLeftU = 0.718f;
    private const float TotalScoreWidthU = 0.1f;
    private const float TotalV = 0.918f;

    // ステージごとのモジュール。kill の下線（v 0.621）とカードの下端（v 0.7758）の間に、
    // スコアボードの行と同じ格子（5 列）で並べる。モジュールが 10 個なら 2 段になる。
    private const float ModuleTopV = 0.6644f;
    private const float ModuleIconSize = 0.032f;
    private const int ModuleColumns = 5;
    private static readonly Vector2 ModuleSpacing = new Vector2(0.05f, 0.038f);

    /// <summary>TextMeshPro（3D）は fontSize 1 で 1 文字の高さが約 0.1m。</summary>
    private const float StageKillFontSize = 0.3f;

    private const float TotalFontSize = 0.36f;

    // ===== 操作説明（action_image の 3 枚を測った値）=====

    /// <summary>画像の中で絵が描かれている範囲と、真ん中の矢印（→）の高さ。余白を除いて並べるのに使う。</summary>
    private readonly struct GuideImage
    {
        public readonly float Left;
        public readonly float Right;
        public readonly float Top;
        public readonly float Bottom;
        public readonly float Arrow;

        public GuideImage(float left, float right, float top, float bottom, float arrow)
        {
            Left = left;
            Right = right;
            Top = top;
            Bottom = bottom;
            Arrow = arrow;
        }
    }

    private static readonly GuideImage GunImage = new GuideImage(0.0059f, 0.9441f, 0.3035f, 0.7201f, 0.4998f);
    private static readonly GuideImage SlashImage = new GuideImage(0.0061f, 0.8897f, 0.1612f, 0.7327f, 0.5144f);
    private static readonly GuideImage ChargeImage = new GuideImage(0.0061f, 0.9847f, 0.2748f, 0.7147f, 0.5445f);

    /// <summary>絵と絵の間、HP の背景との間のすき間（HPEXPInfo の中の長さ）。</summary>
    private const float GuideGap = 0.03f;

    [MenuItem("Tools/UI/リザルトと操作説明を組み立てる")]
    private static void Build()
    {
        Sprite plane = ImportAsSprite(ResultPlanePath);
        Sprite gun = ImportAsSprite(GunImagePath);
        Sprite slash = ImportAsSprite(SlashImagePath);
        Sprite charge = ImportAsSprite(ChargeImagePath);
        if (plane == null || gun == null || slash == null || charge == null)
        {
            Debug.LogError("[ResultAndGuideBuilder] Zawa さんの素材が見つかりません。" + ZawaRoot);
            return;
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(SpriteMaterialPath);
        var fontPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FontSourcePath);
        TMP_Text fontSource = fontPrefab != null ? fontPrefab.GetComponentInChildren<TMP_Text>(true) : null;

        // モジュールのアイコンは、スコアボードの行の見本と同じマテリアル・大きさの基準にする。
        Transform rowIconTransform = fontPrefab != null ? fontPrefab.transform.Find("IconTemplate") : null;
        SpriteRenderer rowIcon =
            rowIconTransform != null ? rowIconTransform.GetComponent<SpriteRenderer>() : null;

        GameObject board = BuildResultBoard(
            plane,
            material,
            fontSource,
            rowIcon,
            out float boardHeight
        );
        RemoveFromUIManager(board.name);
        NestIntoPassthroughPanel(board, boardHeight);
        bool guideAdded = AddActionGuide(gun, slash, charge, material);

        AssetDatabase.SaveAssets();
        Debug.Log(
            $"[ResultAndGuideBuilder] {ResultBoardPath} を作って PassthroughPanel に入れました。"
                + (guideAdded ? " HudPanel に ActionGuide を足しました。" : ""),
            board
        );
    }

    /// <summary>素材は Default の設定で入っているので、SpriteRenderer で使えるように Sprite にする。</summary>
    private static Sprite ImportAsSprite(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            return null;
        }

        if (
            importer.textureType != TextureImporterType.Sprite
            || importer.spriteImportMode != SpriteImportMode.Single
            || !importer.alphaIsTransparency
        )
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static GameObject BuildResultBoard(
        Sprite plane,
        Material material,
        TMP_Text fontSource,
        SpriteRenderer rowIcon,
        out float boardHeight
    )
    {
        var root = new GameObject("ResultBoard");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);

        SpriteRenderer planeRenderer = AddSprite("Plane", visual.transform, plane, material, 0);
        Vector2 planeSize = plane.bounds.size;
        float planeScale = BoardWidth / planeSize.x;
        planeRenderer.transform.localScale = new Vector3(planeScale, planeScale, 1f);
        float height = planeSize.y * planeScale;
        boardHeight = height;

        // 画像の割合 (u, v) → 板の中の位置。z は板より手前に少しずつ出して重なりの順を固定する。
        Vector3 At(float u, float v, float z) =>
            new Vector3((u - 0.5f) * BoardWidth, (0.5f - v) * height, z);

        var stageKills = new TMP_Text[CardLeft.Length];
        var screenshotFrames = new SpriteRenderer[CardLeft.Length];
        for (int i = 0; i < CardLeft.Length; i++)
        {
            SpriteRenderer frame = AddSprite($"Stage{i + 1}Screenshot", visual.transform, null, material, 1);
            frame.transform.localPosition = At(CardLeft[i] + ShotCenterU, ShotV, -0.002f);
            screenshotFrames[i] = frame;

            TextMeshPro kills = AddText(
                $"Stage{i + 1}Kills",
                visual.transform,
                fontSource,
                StageKillFontSize,
                TextAlignmentOptions.Right,
                new Vector2(KillWidthU * BoardWidth, 0.06f)
            );
            kills.transform.localPosition = At(CardLeft[i] + KillCenterU, KillV, -0.004f);
            stageKills[i] = kills;
        }

        TextMeshPro totalKills = AddText(
            "TotalKills",
            visual.transform,
            fontSource,
            TotalFontSize,
            TextAlignmentOptions.Left,
            new Vector2(TotalKillsWidthU * BoardWidth, 0.06f)
        );
        totalKills.transform.localPosition = At(TotalKillsLeftU + TotalKillsWidthU * 0.5f, TotalV, -0.004f);

        TextMeshPro totalScore = AddText(
            "TotalScore",
            visual.transform,
            fontSource,
            TotalFontSize,
            TextAlignmentOptions.Left,
            new Vector2(TotalScoreWidthU * BoardWidth, 0.06f)
        );
        totalScore.transform.localPosition = At(TotalScoreLeftU + TotalScoreWidthU * 0.5f, TotalV, -0.004f);

        // ステージごとのモジュール。見本は非アクティブにして、実行中に ResultBoard が複製する。
        SpriteRenderer iconTemplate = AddSprite(
            "ModuleIconTemplate",
            visual.transform,
            rowIcon != null ? rowIcon.sprite : null,
            rowIcon != null ? rowIcon.sharedMaterial : material,
            1
        );
        float iconScale =
            iconTemplate.sprite != null ? ModuleIconSize / iconTemplate.sprite.bounds.size.x : 1f;
        iconTemplate.transform.localScale = new Vector3(iconScale, iconScale, 1f);
        iconTemplate.transform.localPosition = new Vector3(0f, 0f, -0.003f);
        iconTemplate.gameObject.SetActive(false);

        var moduleGrids = new Transform[CardLeft.Length];
        float gridHalfWidth = (ModuleColumns - 1) * 0.5f * ModuleSpacing.x;
        for (int i = 0; i < CardLeft.Length; i++)
        {
            var grid = new GameObject($"Stage{i + 1}Modules").transform;
            grid.SetParent(visual.transform, false);
            grid.localPosition =
                At(CardLeft[i] + ShotCenterU, ModuleTopV, -0.003f) - new Vector3(gridHalfWidth, 0f, 0f);
            moduleGrids[i] = grid;
        }

        var board = root.AddComponent<ResultBoard>();
        var so = new SerializedObject(board);
        SetArray(so.FindProperty("_stageKills"), stageKills);
        SetArray(so.FindProperty("_screenshotFrames"), screenshotFrames);
        so.FindProperty("_screenshotSize").vector2Value = new Vector2(
            ShotWidthU * BoardWidth,
            ShotHeightV * height
        );
        so.FindProperty("_totalKills").objectReferenceValue = totalKills;
        so.FindProperty("_totalScore").objectReferenceValue = totalScore;
        so.FindProperty("_catalog").objectReferenceValue = FindCatalog();
        so.FindProperty("_moduleIconTemplate").objectReferenceValue = iconTemplate;
        SetArray(so.FindProperty("_moduleGrids"), moduleGrids);
        so.FindProperty("_moduleColumns").intValue = ModuleColumns;
        so.FindProperty("_moduleIconSpacing").vector2Value = ModuleSpacing;
        so.ApplyModifiedPropertiesWithoutUndo();

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, ResultBoardPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    /// <summary>
    /// PassthroughPanel の板（Visual）の子にして、「ゲームに戻る」ボタン（Board）の上に置く。
    /// ★Visual の子なので、ボタンと一緒に CRT 演出で開閉し、同じアンカー（HUD の位置）に付いていく。
    /// </summary>
    private static void NestIntoPassthroughPanel(GameObject boardPrefab, float boardHeight)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PassthroughPanelPath);
        try
        {
            var panel = root.GetComponent<PassthroughPanel>();
            Transform visual = root.transform.Find("Visual");
            if (panel == null || visual == null)
            {
                Debug.LogError("[ResultAndGuideBuilder] PassthroughPanel に Visual が見つかりません。");
                return;
            }

            Transform old = visual.Find(boardPrefab.name);
            if (old != null)
            {
                Object.DestroyImmediate(old.gameObject);
            }

            // ボタンの板は 1m の立方体を縮めた物なので、上端は「位置 ＋ 高さの半分」。
            Transform button = visual.Find("Board");
            float buttonTop =
                button != null ? button.localPosition.y + button.localScale.y * 0.5f : 0f;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(boardPrefab, visual);
            instance.transform.localScale = Vector3.one * ResultBoardScale;

            // z はボタンの表の絵（Face）と同じ面。ボタンの立方体の手前の面よりわずかに前。
            instance.transform.localPosition = new Vector3(
                0f,
                buttonTop + ResultBoardGap + boardHeight * ResultBoardScale * 0.5f,
                -0.01f
            );

            var so = new SerializedObject(panel);
            so.FindProperty("_resultBoard").objectReferenceValue =
                instance.GetComponent<ResultBoard>();
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PassthroughPanelPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>以前の置き場所（UIManager の直下）に残っていたら外す。</summary>
    private static void RemoveFromUIManager(string boardName)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(UIManagerPath);
        try
        {
            Transform old = root.transform.Find(boardName);
            if (old == null)
            {
                return;
            }

            Object.DestroyImmediate(old.gameObject);
            PrefabUtility.SaveAsPrefabAsset(root, UIManagerPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>
    /// HP の背景（HpBackground）の下に、左端をそろえて 銃 → 斬撃 → チャージ斬撃 の順に横へ並べる。
    /// ★3 枚は同じ縮尺にする（コントローラーの絵の大きさがそろう）。真ん中の矢印の高さもそろえる。
    /// ★HPEXPInfo の子にするので、HUD の PhaseVisibility が HP と一緒に出し入れする。
    /// </summary>
    private static bool AddActionGuide(Sprite gun, Sprite slash, Sprite charge, Material material)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(HudPanelPath);
        try
        {
            Transform console = root.transform.Find("HUDFolder/HPEXPInfo");
            SpriteRenderer background =
                console != null ? console.Find("HpBackground")?.GetComponent<SpriteRenderer>() : null;
            if (background == null)
            {
                Debug.LogError("[ResultAndGuideBuilder] HudPanel に HUDFolder/HPEXPInfo/HpBackground が見つかりません。");
                return false;
            }

            Transform old = console.Find("ActionGuide");
            if (old != null)
            {
                Object.DestroyImmediate(old.gameObject);
            }

            // HP の背景の左端・下端・幅（HPEXPInfo の中の座標）。背景は回転していない。
            Bounds local = background.localBounds;
            Transform bg = background.transform;
            float left = bg.localPosition.x + local.min.x * bg.localScale.x;
            float bottom = bg.localPosition.y + local.min.y * bg.localScale.y;
            float width = local.size.x * bg.localScale.x;

            var guide = new GameObject("ActionGuide");
            guide.transform.SetParent(console, false);

            var items = new[] { (gun, GunImage, "Gun"), (slash, SlashImage, "Slash"), (charge, ChargeImage, "ChargeSlash") };

            // 3 枚の絵の幅の合計を、背景の幅に収める縮尺。
            float contentWidth = 0f;
            foreach (var (sprite, image, _) in items)
            {
                contentWidth += (image.Right - image.Left) * sprite.bounds.size.x;
            }

            float scale = (width - GuideGap * (items.Length - 1)) / contentWidth;

            // 矢印の高さ。いちばん上に出る絵が背景の下端からすき間だけ離れるように決める。
            float above = 0f;
            foreach (var (sprite, image, _) in items)
            {
                above = Mathf.Max(above, (image.Arrow - image.Top) * sprite.bounds.size.y * scale);
            }

            float arrowY = bottom - GuideGap - above;

            var renderers = new SpriteRenderer[items.Length];
            float cursor = left;
            for (int i = 0; i < items.Length; i++)
            {
                var (sprite, image, name) = items[i];
                Vector2 size = (Vector2)sprite.bounds.size * scale;

                // ★背景用のマテリアル（描画順 2900）を HP の背景と共用するので、同じ順番のままだと
                //   背景を広げて重ねたときに距離次第で背景が手前に来る。Order in Layer で必ず後に描く。
                SpriteRenderer renderer = AddSprite(name, guide.transform, sprite, material, 1);
                renderer.transform.localScale = new Vector3(scale, scale, 1f);
                renderer.transform.localPosition = new Vector3(
                    cursor + (0.5f - image.Left) * size.x,
                    arrowY + (image.Arrow - 0.5f) * size.y,
                    0f
                );
                renderers[i] = renderer;

                cursor += (image.Right - image.Left) * size.x + GuideGap;
            }

            // チャージ斬撃はモジュールを適用するまで出さない。
            renderers[2].gameObject.SetActive(false);

            var actionGuide = guide.AddComponent<ActionGuide>();
            var so = new SerializedObject(actionGuide);
            so.FindProperty("_gun").objectReferenceValue = renderers[0];
            so.FindProperty("_slash").objectReferenceValue = renderers[1];
            so.FindProperty("_chargeSlash").objectReferenceValue = renderers[2];
            so.FindProperty("_chargeUpgrade").objectReferenceValue = FindChargeUpgrade();
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, HudPanelPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>全モジュールの一覧（強化選択・スコアボードと同じカタログ）。</summary>
    private static UpgradeCatalog FindCatalog()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:UpgradeCatalog"))
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UpgradeCatalog>(AssetDatabase.GUIDToAssetPath(guid));
            if (catalog != null)
            {
                return catalog;
            }
        }

        Debug.LogWarning("[ResultAndGuideBuilder] UpgradeCatalog が見つかりません。ResultBoard の _catalog を手で入れてください。");
        return null;
    }

    /// <summary>モジュールの Prefab に ChargeModule が付いている強化を探す（ファイル名に頼らない）。</summary>
    private static UpgradeData FindChargeUpgrade()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:UpgradeData"))
        {
            var data = AssetDatabase.LoadAssetAtPath<UpgradeData>(AssetDatabase.GUIDToAssetPath(guid));
            if (
                data != null
                && data.modulePrefab != null
                && data.modulePrefab.GetComponentInChildren<ChargeModule>(true) != null
            )
            {
                return data;
            }
        }

        Debug.LogWarning("[ResultAndGuideBuilder] チャージのモジュールが見つかりません。ActionGuide の _chargeUpgrade を手で入れてください。");
        return null;
    }

    private static SpriteRenderer AddSprite(string name, Transform parent, Sprite sprite, Material material, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        if (material != null)
        {
            renderer.sharedMaterial = material;
        }

        renderer.sortingOrder = order;
        return renderer;
    }

    private static TextMeshPro AddText(
        string name,
        Transform parent,
        TMP_Text fontSource,
        float fontSize,
        TextAlignmentOptions alignment,
        Vector2 box
    )
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshPro>();
        if (fontSource != null)
        {
            text.font = fontSource.font;
            text.fontSharedMaterial = fontSource.fontSharedMaterial;
        }

        text.text = "-";
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.color = Color.white;
        text.rectTransform.sizeDelta = box;

        // 板（0）とスクリーンショット（1）より手前に描く。
        text.sortingOrder = 2;
        return text;
    }

    private static void SetArray(SerializedProperty property, Object[] values)
    {
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
