using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>E-5 銃の爆発エフェクト。見た目の外縁を爆発の判定半径に合わせる。</summary>
[DisallowMultipleComponent]
public sealed class GunExplosionEffect : MonoBehaviour, IPlayableEffect
{
    const int LayerCount = 5;

    [SerializeField, FormerlySerializedAs("effectShader")] private Shader _shader;
    [SerializeField, Min(0.01f), FormerlySerializedAs("duration")] private float _duration = 0.9f;
    [SerializeField, Min(0.01f), FormerlySerializedAs("radius")] private float _size = 0.42f;
    [SerializeField, Min(0f), FormerlySerializedAs("gravityMultiplier")] private float _gravityMultiplier = 0.15f;
    [SerializeField, FormerlySerializedAs("glowColor")] private Color _glowColor = new Color(1.5f, 0.42f, 0.06f, 0.26f);
    [SerializeField, FormerlySerializedAs("fireColor")] private Color _fireColor = new Color(2.4f, 0.55f, 0.07f, 0.72f);
    [SerializeField, FormerlySerializedAs("coreColor")] private Color _coreColor = new Color(3.2f, 2.15f, 0.75f, 0.96f);
    [SerializeField, FormerlySerializedAs("sparkColor")] private Color _sparkColor = new Color(2.5f, 0.52f, 0.06f, 0.88f);
    [SerializeField, FormerlySerializedAs("smokeColor")] private Color _smokeColor = new Color(0.05f, 0.042f, 0.036f, 0.8f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    static readonly int SeedId = Shader.PropertyToID("_Seed");
    static readonly int GravityId = Shader.PropertyToID("_Gravity");
    static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
    static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");

    readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
    MaterialPropertyBlock propertyBlock;
    float elapsed;
    float playbackRadius;
    bool isPlaying;
    int burstIndex;
    bool loggedMissingReferenceError;

    public bool IsPlaying => isPlaying;
    public float PlaybackRadius => playbackRadius > 0f ? playbackRadius : Mathf.Max(0.01f, _size);

    void Awake()
    {
        if (Application.isPlaying)
            EnsureCreated();
    }

    void OnEnable()
    {
        if (!Application.isPlaying)
            return;

        EnsureCreated();
        BeginPlayback(_size);
    }

    void Update()
    {
        if (Application.isPlaying && isPlaying)
            AdvancePlayback(Time.deltaTime);
    }

    public void Play()
    {
        Play(_size);
    }

    public void Play(float explosionRadius)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        EnsureCreated();
        BeginPlayback(explosionRadius);
    }

    public void Stop()
    {
        isPlaying = false;
        elapsed = 0f;
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    internal void ApplyEditorPreview(float progress)
    {
        if (Application.isPlaying)
            return;

        EnsureCreated();
        playbackRadius = Mathf.Max(0.01f, _size);
        ApplyFrame(Mathf.Clamp01(progress));
    }

    internal void ClearGeneratedLayers()
    {
        for (int i = renderers.Count - 1; i >= 0; i--)
            DestroyLayer(renderers[i]);
        renderers.Clear();
    }

    void BeginPlayback(float explosionRadius)
    {
        playbackRadius = Mathf.Max(0.01f, explosionRadius);
        elapsed = 0f;
        isPlaying = true;
        burstIndex = (burstIndex + 1) % 1024;
        ApplyFrame(0f);
    }

    void AdvancePlayback(float deltaTime)
    {
        float playDuration = Mathf.Max(0.01f, _duration);
        elapsed = Mathf.Min(elapsed + Mathf.Max(0f, deltaTime), playDuration);
        ApplyFrame(elapsed / playDuration);
        if (elapsed < playDuration)
            return;

        isPlaying = false;
        gameObject.SetActive(false);
    }

    void ApplyFrame(float progress)
    {
        if (renderers.Count != LayerCount)
            return;

        // 各層のメッシュは判定半径 1 を基準に作り、層の拡大率に判定半径をそのまま使う。
        Vector3 scale = Vector3.one * PlaybackRadius;
        for (int i = 0; i < renderers.Count; i++)
            renderers[i].transform.localScale = scale;

        SetLayerProperties(renderers[0], _glowColor, progress);
        SetLayerProperties(renderers[1], _fireColor, progress);
        SetLayerProperties(renderers[2], _coreColor, progress);
        SetLayerProperties(renderers[3], _sparkColor, progress);
        SetLayerProperties(renderers[4], _smokeColor, progress);
    }

    void EnsureCreated()
    {
        if (_shader == null)
        {
            if (!loggedMissingReferenceError)
            {
                loggedMissingReferenceError = true;
                Debug.LogError("[GunExplosionEffect] Shader 参照が未設定のため生成しません。", this);
            }
            return;
        }
        bool isTransientRuntimeObject = gameObject.hideFlags == HideFlags.HideAndDontSave;
        if (HasCreatedLayers() || (!gameObject.scene.IsValid() && !isTransientRuntimeObject))
            return;
#if UNITY_EDITOR
        if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this))
            return;
#endif

        ClearGeneratedLayers();
        propertyBlock = new MaterialPropertyBlock();
        // 煙以外は加算合成なので描画順に依存しない。煙だけ先に描いて背景を暗く沈める。
        renderers.Add(CreateLayer("WarmGlow",
            CreateBillboardMesh("WarmGlow", 1, 0.1f, 1.15f, 0f, 0f, 1f), 0));
        renderers.Add(CreateLayer("FireballPuffs",
            CreateBillboardMesh("FireballPuffs", 13, 0.47f, 0.26f, 0.06f, 0.5f, 1.8f), 1));
        renderers.Add(CreateLayer("HotCore",
            CreateBillboardMesh("HotCore", 1, 0.2f, 0.62f, 0f, 0f, 1f), 2));
        renderers.Add(CreateLayer("RadialSparks",
            CreateSparkMesh("RadialSparks", 72, 0.06f, 0.2f, 0.36f, 1f, 0.1f), 3));
        renderers.Add(CreateLayer("SmokePuffs",
            CreateBillboardMesh("SmokePuffs", 13, 1.37f, 0.28f, 0.12f, 0.48f, 1.8f), 4));
    }

    bool HasCreatedLayers()
    {
        if (renderers.Count != LayerCount)
            return false;

        for (int i = 0; i < renderers.Count; i++)
            if (renderers[i] == null)
                return false;
        return true;
    }

    MeshRenderer CreateLayer(string layerName, Mesh mesh, int layerType)
    {
        var layer = new GameObject(layerName) { hideFlags = HideFlags.HideAndDontSave };
        layer.transform.SetParent(transform, false);
        layer.layer = gameObject.layer;
        var filter = layer.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        mesh.hideFlags = HideFlags.HideAndDontSave;
        var renderer = layer.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = new Material(_shader)
        {
            name = $"{layerName} (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        renderer.sharedMaterial.SetFloat(LayerId, layerType);
        if (layerType == 4)
        {
            renderer.sharedMaterial.SetFloat(SrcBlendId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            renderer.sharedMaterial.SetFloat(DstBlendId, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            renderer.sharedMaterial.renderQueue = 2990;
        }
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return renderer;
    }

    void SetLayerProperties(MeshRenderer target, Color color, float progress)
    {
        propertyBlock ??= new MaterialPropertyBlock();
        propertyBlock.SetColor(BaseColorId, color);
        propertyBlock.SetFloat(ProgressId, progress);
        propertyBlock.SetFloat(SeedId, burstIndex * 0.618034f);
        Vector3 gravity = target.transform.InverseTransformVector(
            Physics.gravity * _gravityMultiplier * _duration * _duration);
        propertyBlock.SetVector(GravityId, gravity);
        target.SetPropertyBlock(propertyBlock);
    }

    void OnDisable()
    {
        isPlaying = false;
        elapsed = 0f;
    }

    void OnDestroy() => ClearGeneratedLayers();

    static void DestroyLayer(MeshRenderer renderer)
    {
        if (renderer == null)
            return;

        Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        Material material = renderer.sharedMaterial;
        if (Application.isPlaying)
        {
            Destroy(renderer.gameObject);
            Destroy(mesh);
            Destroy(material);
        }
        else
        {
            DestroyImmediate(renderer.gameObject);
            DestroyImmediate(mesh);
            DestroyImmediate(material);
        }
    }

    /// <summary>
    /// シェーダー側でカメラへ向けるビルボード群を作る。頂点位置は塊の中心だけを持ち、
    /// 角の展開と移動はシェーダーで行う。距離と大きさは判定半径 1 を基準にした値。
    /// </summary>
    static Mesh CreateBillboardMesh(
        string meshName,
        int count,
        float seedOffset,
        float halfSize,
        float startDistance,
        float endDistance,
        float growth)
    {
        var vertices = new List<Vector3>(count * 4);
        var uv = new List<Vector2>(count * 4);
        var motion = new List<Vector4>(count * 4);
        var shape = new List<Vector4>(count * 4);
        var triangles = new List<int>(count * 6);

        for (int i = 0; i < count; i++)
        {
            float seed = i * 2.3999632f + seedOffset;
            Vector3 direction = Vector3.zero;
            float distanceScale = 1f;
            float sizeScale = 1f;
            if (count > 1)
            {
                float vertical = 1f - 2f * (i + 0.5f) / count;
                float horizontal = Mathf.Sqrt(Mathf.Max(0f, 1f - vertical * vertical));
                direction = new Vector3(Mathf.Cos(seed) * horizontal, vertical, Mathf.Sin(seed) * horizontal);
                distanceScale = Mathf.Lerp(0.72f, 1.1f, Mathf.Abs(Mathf.Sin(seed * 1.37f)));
                sizeScale = Mathf.Lerp(0.62f, 1.3f, Mathf.Abs(Mathf.Cos(seed * 0.83f)));
            }

            int first = vertices.Count;
            var motionValue = new Vector4(direction.x, direction.y, direction.z, Mathf.Repeat(seed * 0.173f, 1f));
            var shapeValue = new Vector4(
                halfSize * sizeScale,
                startDistance * distanceScale,
                endDistance * distanceScale,
                growth);
            for (int corner = 0; corner < 4; corner++)
            {
                vertices.Add(direction * startDistance);
                uv.Add(new Vector2(corner >= 2 ? 1f : 0f, corner == 1 || corner == 2 ? 1f : 0f));
                motion.Add(motionValue);
                shape.Add(shapeValue);
            }
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }

        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, motion);
        mesh.SetUVs(2, shape);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 3.2f);
        mesh.UploadMeshData(true);
        return mesh;
    }

    static Mesh CreateSparkMesh(
        string meshName,
        int count,
        float startMin,
        float startMax,
        float reachMin,
        float reachMax,
        float delayMax)
    {
        var vertices = new List<Vector3>(count * 4);
        var uv = new List<Vector2>(count * 4);
        var motion = new List<Vector4>(count * 4);
        var shape = new List<Vector4>(count * 4);
        var triangles = new List<int>(count * 6);

        for (int i = 0; i < count; i++)
        {
            float seed = i * 2.3999632f + 0.31f;
            float vertical = 1f - 2f * (i + 0.5f) / count;
            float horizontal = Mathf.Sqrt(Mathf.Max(0f, 1f - vertical * vertical));
            float azimuth = seed + Mathf.Sin(seed * 1.73f) * 0.16f;
            Vector3 direction = new Vector3(
                Mathf.Cos(azimuth) * horizontal,
                vertical,
                Mathf.Sin(azimuth) * horizontal);

            float start = Mathf.Lerp(startMin, startMax, Mathf.Abs(Mathf.Sin(seed * 0.91f)));
            // 大半は短く、一部だけ遠くまで飛ぶように偏らせる。
            float reach = Mathf.Lerp(reachMin, reachMax, Mathf.Pow(Mathf.Abs(Mathf.Cos(seed * 1.19f)), 2.2f));
            float width = Mathf.Lerp(0.007f, 0.015f, Mathf.Abs(Mathf.Sin(seed * 1.71f)));
            float delay = Mathf.Lerp(0f, delayMax, Mathf.Abs(Mathf.Cos(seed * 0.67f)));
            float life = Mathf.Lerp(0.34f, 0.74f, Mathf.Abs(Mathf.Sin(seed * 2.33f)));
            var motionValue = new Vector4(direction.x * reach, direction.y * reach, direction.z * reach, delay);
            var shapeValue = new Vector4(width, life, Mathf.Repeat(seed * 0.173f, 1f), 0f);

            // 頂点は開始点に置き、尾と先端の位置・カメラ向きの幅はシェーダーで展開する。
            int first = vertices.Count;
            for (int corner = 0; corner < 4; corner++)
            {
                vertices.Add(direction * start);
                uv.Add(new Vector2(corner >= 2 ? 1f : 0f, corner == 1 || corner == 2 ? 1f : 0f));
                motion.Add(motionValue);
                shape.Add(shapeValue);
            }

            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 3);
        }

        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, motion);
        mesh.SetUVs(2, shape);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 3.2f);
        mesh.UploadMeshData(true);
        return mesh;
    }
}
