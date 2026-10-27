using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// ベイクしたライトマップ情報をプレハブに保持し、配置・生成時に復元するコンポーネント。
/// プレハブのルートに付けて使う。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class PrefabLightmapData : MonoBehaviour
{
    [Serializable]
    struct RendererInfo
    {
        public Renderer renderer;
        public int lightmapIndex;          // m_Lightmaps 内のローカルインデックス
        public Vector4 lightmapScaleOffset;
    }

    [Serializable]
    struct LightInfo
    {
        public Light light;
        public LightmapBakeType lightmapBakeType;
        public MixedLightingMode mixedLightingMode;
        public int occlusionMaskChannel;
        public int probeOcclusionLightIndex;
    }

    [SerializeField] RendererInfo[] m_RendererInfo = Array.Empty<RendererInfo>();
    [SerializeField] Texture2D[] m_Lightmaps = Array.Empty<Texture2D>();
    [SerializeField] Texture2D[] m_LightmapsDir = Array.Empty<Texture2D>();
    [SerializeField] Texture2D[] m_ShadowMasks = Array.Empty<Texture2D>();
    [SerializeField] LightInfo[] m_LightInfo = Array.Empty<LightInfo>();

    // 同じテクスチャは再登録しないので、何度呼ばれても結果は同じ
    void OnEnable() => Apply();

#if UNITY_EDITOR
    // ★エディタ上では、Prefab モードへの出入り・シーンの切り替え・ライティングの読み直しで
    //   LightmapSettings（ライトマップの配列とモード）がシーンの物に戻されることがある。
    //   戻されると Renderer は「別のライトマップの番号」を指したままになり、ライトマップの模様が
    //   そのまま貼られたように見える（モードが Directional に戻ると真っ白にも飛ぶ）。
    //   崩れていたら貼り直す。実行中は起動時の Apply 1回で崩れないので、エディタだけで見る。
    void Update()
    {
        if (Application.isPlaying || IsApplied()) return;
        Apply();

        // 毎フレーム戻される場合に Console を埋めないよう、知らせるのは最初の1回だけ。
        if (!m_ReapplyLogged)
        {
            m_ReapplyLogged = true;
            Debug.Log($"[PrefabLightmapData] {name}: ライトマップが外れていたので貼り直しました。", this);
        }
    }

    [NonSerialized] bool m_ReapplyLogged;

    /// <summary>モードと、最初の Renderer が自分のライトマップの正しい範囲を指しているかを見る。</summary>
    bool IsApplied()
    {
        if (!HasAny(m_LightmapsDir) && LightmapSettings.lightmapsMode != LightmapsMode.NonDirectional) return false;

        foreach (var info in m_RendererInfo)
        {
            if (info.renderer == null || info.lightmapIndex < 0 || info.lightmapIndex >= m_Lightmaps.Length) continue;
            var maps = LightmapSettings.lightmaps;
            int index = info.renderer.lightmapIndex;
            return index >= 0 && index < maps.Length
                && maps[index].lightmapColor == m_Lightmaps[info.lightmapIndex]
                && info.renderer.lightmapScaleOffset == info.lightmapScaleOffset;
        }
        return true;
    }
#endif

    public void Apply()
    {
        if (m_RendererInfo == null || m_RendererInfo.Length == 0) return;

        // 現在のシーンのライトマップ配列に、このプレハブのライトマップを追加
        var lightmaps = new List<LightmapData>(LightmapSettings.lightmaps);
        var indexMap = new int[m_Lightmaps.Length];

        for (int i = 0; i < m_Lightmaps.Length; i++)
        {
            var color = m_Lightmaps[i];
            int found = lightmaps.FindIndex(d => d.lightmapColor == color);
            if (found < 0)
            {
                lightmaps.Add(new LightmapData
                {
                    lightmapColor = color,
                    lightmapDir = GetOrNull(m_LightmapsDir, i),
                    shadowMask = GetOrNull(m_ShadowMasks, i),
                });
                found = lightmaps.Count - 1;
            }
            indexMap[i] = found;
        }
        LightmapSettings.lightmaps = lightmaps.ToArray();

        // ★ライトマップを Non-Directional で焼いてあり、方向マップ（_dir）が1枚も無い場合。
        //   読み込む側のシーン（Main など）が Directional のままだと、シェーダーが「無い方向マップ」の値で
        //   明るさを割り算し（URP の SampleDirectionalLightmap）、真っ白に飛ぶ。モードを焼いたときにそろえる。
        if (!HasAny(m_LightmapsDir))
        {
            LightmapSettings.lightmapsMode = LightmapsMode.NonDirectional;
        }

        // 各 Renderer を追加先のインデックスに付け替え
        foreach (var info in m_RendererInfo)
        {
            if (info.renderer == null) continue;
            if (info.lightmapIndex < 0 || info.lightmapIndex >= indexMap.Length) continue;
            info.renderer.lightmapIndex = indexMap[info.lightmapIndex];
            info.renderer.lightmapScaleOffset = info.lightmapScaleOffset;
        }

        // Baked / Mixed ライトを「ベイク済み」として扱わせる（二重に照らされるのを防ぐ）
        foreach (var info in m_LightInfo)
        {
            if (info.light == null) continue;
            info.light.bakingOutput = new LightBakingOutput
            {
                isBaked = true,
                lightmapBakeType = info.lightmapBakeType,
                mixedLightingMode = info.mixedLightingMode,
                occlusionMaskChannel = info.occlusionMaskChannel,
                probeOcclusionLightIndex = info.probeOcclusionLightIndex,
            };
        }
    }

    static Texture2D GetOrNull(Texture2D[] array, int i)
        => array != null && i < array.Length ? array[i] : null;

    static bool HasAny(Texture2D[] array)
    {
        if (array == null) return false;
        foreach (var texture in array)
        {
            if (texture != null) return true;
        }
        return false;
    }

#if UNITY_EDITOR
    const string OutputRoot = "Assets/PrefabLightmaps";

    /// <summary>
    /// 開いているシーンをベイクし、PrefabLightmapData を持つ全プレハブにライトマップ情報を保存する。
    /// </summary>
    [MenuItem("Tools/Prefab Lightmap/Bake and Store")]
    static void BakeAndStore()
    {
        var targets = FindObjectsByType<PrefabLightmapData>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (targets.Length == 0)
        {
            Debug.LogWarning("[PrefabLightmapData] シーン内に PrefabLightmapData が見つかりません。");
            return;
        }

        if (!Lightmapping.Bake())
        {
            Debug.LogError("[PrefabLightmapData] ベイクに失敗しました。");
            return;
        }

        foreach (var t in targets) t.Store();
        AssetDatabase.SaveAssets();
    }

    void Store()
    {
        var root = PrefabUtility.GetOutermostPrefabInstanceRoot(gameObject);
        string baseName = root != null ? root.name : gameObject.name;
        string folder = EnsureFolder(baseName);

        var sceneMaps = LightmapSettings.lightmaps;
        var renderers = new List<RendererInfo>();
        var colors = new List<Texture2D>();
        var dirs = new List<Texture2D>();
        var masks = new List<Texture2D>();
        var sceneIndices = new List<int>(); // ローカル番号 → シーン側の番号

        foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
        {
            int si = r.lightmapIndex;
            if (si < 0 || si >= sceneMaps.Length) continue; // ライトマップ未使用

            int local = sceneIndices.IndexOf(si);
            if (local < 0)
            {
                local = sceneIndices.Count;
                sceneIndices.Add(si);
                var d = sceneMaps[si];
                // シーン側を再ベイクしても消えないよう、専用フォルダへコピーして参照する
                colors.Add(CopyTexture(d.lightmapColor, folder, $"{baseName}_{local}_light"));
                dirs.Add(CopyTexture(d.lightmapDir, folder, $"{baseName}_{local}_dir"));
                masks.Add(CopyTexture(d.shadowMask, folder, $"{baseName}_{local}_shadowmask"));
            }

            renderers.Add(new RendererInfo
            {
                renderer = r,
                lightmapIndex = local,
                lightmapScaleOffset = r.lightmapScaleOffset,
            });
        }

        var lights = new List<LightInfo>();
        foreach (var l in GetComponentsInChildren<Light>(true))
        {
            var o = l.bakingOutput;
            if (!o.isBaked) continue;
            lights.Add(new LightInfo
            {
                light = l,
                lightmapBakeType = o.lightmapBakeType,
                mixedLightingMode = o.mixedLightingMode,
                occlusionMaskChannel = o.occlusionMaskChannel,
                probeOcclusionLightIndex = o.probeOcclusionLightIndex,
            });
        }

        Undo.RecordObject(this, "Store Prefab Lightmap");
        m_RendererInfo = renderers.ToArray();
        m_Lightmaps = colors.ToArray();
        m_LightmapsDir = dirs.ToArray();
        m_ShadowMasks = masks.ToArray();
        m_LightInfo = lights.ToArray();
        EditorUtility.SetDirty(this);

        // このコンポーネントの変更だけをプレハブアセットに反映
        if (PrefabUtility.IsPartOfPrefabInstance(this))
        {
            string assetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(this);
            PrefabUtility.ApplyObjectOverride(this, assetPath, InteractionMode.AutomatedAction);
        }

        Debug.Log($"[PrefabLightmapData] {baseName}: Renderer {renderers.Count} 個 / ライトマップ {colors.Count} 枚を保存しました。", this);
    }

    static string EnsureFolder(string name)
    {
        if (!AssetDatabase.IsValidFolder(OutputRoot))
            AssetDatabase.CreateFolder("Assets", "PrefabLightmaps");
        string folder = $"{OutputRoot}/{name}";
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder(OutputRoot, name);
        return folder;
    }

    static Texture2D CopyTexture(Texture2D src, string folder, string fileName)
    {
        if (src == null) return null;
        string srcPath = AssetDatabase.GetAssetPath(src);
        if (string.IsNullOrEmpty(srcPath)) return null;

        string dst = $"{folder}/{fileName}{Path.GetExtension(srcPath)}";
        if (File.Exists(dst))
        {
            // 上書き時は GUID を保つため、ファイルだけ差し替える
            File.Copy(srcPath, dst, true);
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
        }
        else
        {
            AssetDatabase.CopyAsset(srcPath, dst);
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
    }
#endif
}
