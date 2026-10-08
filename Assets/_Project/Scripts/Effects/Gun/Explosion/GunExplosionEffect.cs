using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>E-5 銃の爆発エフェクト。</summary>
[DisallowMultipleComponent]
public sealed class GunExplosionEffect : MonoBehaviour, IPlayableEffect
{
    const int LayerCount = 5;

    [SerializeField, FormerlySerializedAs("effectShader")] private Shader _shader;
    [SerializeField, Min(0.01f), FormerlySerializedAs("duration")] private float _duration = 0.68f;
    [SerializeField, Min(0.01f), FormerlySerializedAs("radius")] private float _size = 0.42f;
    [SerializeField, Min(0f), FormerlySerializedAs("gravityMultiplier")] private float _gravityMultiplier = 0.15f;
    [SerializeField, FormerlySerializedAs("glowColor")] private Color _glowColor = new Color(1.5f, 0.08f, 0.002f, 0.26f);
    [SerializeField, FormerlySerializedAs("fireColor")] private Color _fireColor = new Color(2.4f, 0.34f, 0.015f, 0.82f);
    [SerializeField, FormerlySerializedAs("coreColor")] private Color _coreColor = new Color(3.2f, 2.15f, 0.75f, 0.96f);
    [SerializeField, FormerlySerializedAs("sparkColor")] private Color _sparkColor = new Color(2.5f, 0.52f, 0.06f, 0.88f);
    [SerializeField, FormerlySerializedAs("smokeColor")] private Color _smokeColor = new Color(0.14f, 0.11f, 0.08f, 0.16f);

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

        float currentRadius = PlaybackRadius;
        float expansion = 1f - Mathf.Pow(1f - progress, 3f);
        renderers[0].transform.localScale = Vector3.one * currentRadius * Mathf.Lerp(0.72f, 1.62f, expansion);
        renderers[1].transform.localScale = Vector3.one * currentRadius * Mathf.Lerp(0.62f, 1.12f, expansion);
        renderers[2].transform.localScale = Vector3.one * currentRadius * Mathf.Lerp(0.36f, 0.72f, expansion);
        renderers[3].transform.localScale = Vector3.one * currentRadius;
        renderers[4].transform.localScale = Vector3.one * currentRadius * Mathf.Lerp(0.44f, 1.48f, expansion);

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
        var glow = CreateLayer("WarmGlow", CreateCrossMesh("WarmGlow", 0.5f), 0);
        glow.transform.localRotation = Quaternion.Euler(0f, 8f, -7f);
        renderers.Add(glow);
        var fireball = CreateLayer("Fireball", CreateCrossMesh("Fireball", 0.5f), 1);
        fireball.transform.localRotation = Quaternion.Euler(5f, -9f, 11f);
        renderers.Add(fireball);
        var hotCore = CreateLayer("HotCore", CreateCrossMesh("HotCore", 0.5f), 2);
        hotCore.transform.localRotation = Quaternion.Euler(-4f, 6f, -5f);
        renderers.Add(hotCore);
        renderers.Add(CreateLayer("RadialSparks", CreateSparkMesh("RadialSparks", 22, 0.06f, 0.22f, 0.28f, 0.68f, 0.34f), 3));
        var smoke = CreateLayer("SmokeResidue", CreateCrossMesh("SmokeResidue", 0.5f), 4);
        smoke.transform.localRotation = Quaternion.Euler(7f, -5f, 8f);
        renderers.Add(smoke);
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

    static Mesh CreateCrossMesh(string meshName, float radius)
    {
        var vertices = new List<Vector3>(12);
        var uv = new List<Vector2>(12);
        var planeData = new List<Vector4>(12);
        var triangles = new List<int>(18);
        AddQuad(vertices, uv, planeData, triangles, Vector3.right, Vector3.up, radius, 0.02f, Vector3.forward);
        AddQuad(vertices, uv, planeData, triangles, Vector3.right, Vector3.forward,
            radius * 0.94f, -0.01f, Vector3.down);
        AddQuad(vertices, uv, planeData, triangles, Vector3.up, Vector3.forward,
            radius * 0.88f, 0.04f, Vector3.right);

        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(2, planeData);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
        mesh.UploadMeshData(true);
        return mesh;
    }

    static void AddQuad(
        List<Vector3> vertices,
        List<Vector2> uv,
        List<Vector4> planeData,
        List<int> triangles,
        Vector3 axisA,
        Vector3 axisB,
        float radius,
        float depth,
        Vector3 planeNormal)
    {
        int first = vertices.Count;
        Vector3 center = Vector3.forward * depth;
        vertices.Add(center + (-axisA - axisB) * radius);
        vertices.Add(center + (-axisA + axisB) * radius);
        vertices.Add(center + (axisA + axisB) * radius);
        vertices.Add(center + (axisA - axisB) * radius);
        uv.Add(new Vector2(0f, 0f));
        uv.Add(new Vector2(0f, 1f));
        uv.Add(new Vector2(1f, 1f));
        uv.Add(new Vector2(1f, 0f));
        var normalData = new Vector4(planeNormal.x, planeNormal.y, planeNormal.z, 0f);
        planeData.Add(normalData);
        planeData.Add(normalData);
        planeData.Add(normalData);
        planeData.Add(normalData);
        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }

    static Mesh CreateSparkMesh(
        string meshName,
        int count,
        float startMin,
        float startMax,
        float travelMin,
        float travelMax,
        float delayMax)
    {
        var vertices = new List<Vector3>(count * 8);
        var uv = new List<Vector2>(count * 8);
        var motion = new List<Vector4>(count * 8);
        var triangles = new List<int>(count * 12);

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
            float travel = Mathf.Lerp(travelMin, travelMax, Mathf.Abs(Mathf.Cos(seed * 1.19f)));
            float width = Mathf.Lerp(0.006f, 0.017f, Mathf.Abs(Mathf.Sin(seed * 1.71f)));
            float delay = Mathf.Lerp(0f, delayMax, Mathf.Abs(Mathf.Cos(seed * 0.67f)));
            Vector3 startPoint = direction * start;
            Vector3 endPoint = startPoint + direction * (0.025f + travel * 0.16f);
            Vector3 side = Vector3.Cross(direction, Vector3.up);
            if (side.sqrMagnitude < 0.0001f)
                side = Vector3.Cross(direction, Vector3.right);
            side = side.normalized * width;
            Vector3 secondSide = Vector3.Cross(direction, side).normalized * width * 0.42f;
            Vector4 motionValue = new Vector4(direction.x * travel, direction.y * travel, direction.z * travel, delay);

            AddSparkQuad(vertices, uv, motion, triangles, startPoint, endPoint, side * 0.46f, side * 0.86f, motionValue);
            AddSparkQuad(vertices, uv, motion, triangles, startPoint, endPoint, secondSide * 0.46f, secondSide * 0.86f, motionValue);
        }

        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, motion);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4.5f);
        mesh.UploadMeshData(true);
        return mesh;
    }

    static void AddSparkQuad(
        List<Vector3> vertices,
        List<Vector2> uv,
        List<Vector4> motion,
        List<int> triangles,
        Vector3 start,
        Vector3 end,
        Vector3 startSide,
        Vector3 endSide,
        Vector4 motionValue)
    {
        int first = vertices.Count;
        vertices.Add(start - startSide);
        vertices.Add(start + startSide);
        vertices.Add(end + endSide);
        vertices.Add(end - endSide);
        uv.Add(new Vector2(0f, 0f));
        uv.Add(new Vector2(0f, 1f));
        uv.Add(new Vector2(1f, 1f));
        uv.Add(new Vector2(1f, 0f));
        motion.Add(motionValue);
        motion.Add(motionValue);
        motion.Add(motionValue);
        motion.Add(motionValue);
        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }
}
