using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>E-4 敵ヒットエフェクト。</summary>
[DisallowMultipleComponent]
public sealed class EnemyHitEffect : MonoBehaviour, IPlayableEffect
{
    const int LayerCount = 4;

    [SerializeField, FormerlySerializedAs("hitShader")] private Shader _shader;
    [SerializeField, Min(0.01f), FormerlySerializedAs("duration")] private float _duration = 0.65f;
    [SerializeField, Min(0.01f), FormerlySerializedAs("radius")] private float _size = 0.65f;
    [SerializeField, Min(0f), FormerlySerializedAs("gravityMultiplier")] private float _gravityMultiplier = 0.8f;
    [SerializeField, FormerlySerializedAs("flashColor")] private Color _flashColor = new Color(2.1f, 0.32f, 0.015f, 0.52f);
    [SerializeField, FormerlySerializedAs("sparkColor")] private Color _sparkColor = new Color(2.4f, 0.28f, 0.01f, 1f);
    [SerializeField, FormerlySerializedAs("emberColor")] private Color _emberColor = new Color(1.6f, 0.12f, 0.005f, 0.8f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    static readonly int GravityId = Shader.PropertyToID("_GravityOS");
    readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
    MaterialPropertyBlock propertyBlock;
    float elapsed;
    bool isPlaying;
    bool loggedMissingReferenceError;

    public bool IsPlaying => isPlaying;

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
        BeginPlayback();
    }

    void Update()
    {
        if (Application.isPlaying && isPlaying)
            AdvancePlayback(Time.deltaTime);
    }

    public void Play()
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
        EnsureCreated();
        BeginPlayback();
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
        ApplyFrame(Mathf.Clamp01(progress));
    }

    internal void ClearGeneratedLayers()
    {
        for (int i = renderers.Count - 1; i >= 0; i--)
            DestroyLayer(renderers[i]);
        renderers.Clear();
    }

    void BeginPlayback()
    {
        elapsed = 0f;
        isPlaying = true;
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
        renderers[0].transform.localScale = Vector3.one * _size * 0.5f;
        renderers[1].transform.localScale = Vector3.one * _size;
        renderers[2].transform.localScale = Vector3.one * _size;
        renderers[3].transform.localScale = Vector3.one * _size;
        SetLayerProperties(renderers[0], _flashColor, progress);
        SetLayerProperties(renderers[1], _sparkColor, progress);
        SetLayerProperties(renderers[2], _emberColor, progress);
        SetLayerProperties(renderers[3], _flashColor, progress);
    }

    void EnsureCreated()
    {
        if (HasCreatedLayers() || !gameObject.scene.IsValid())
            return;
        if (_shader == null)
        {
            if (!loggedMissingReferenceError)
            {
                loggedMissingReferenceError = true;
                Debug.LogError("[EnemyHitEffect] Shader 参照が未設定のため生成しません。", this);
            }
            return;
        }
        ClearGeneratedLayers();
        propertyBlock = new MaterialPropertyBlock();
        renderers.Add(CreateLayer("ImpactFlash", CreateFlashMesh(), 0));
        renderers.Add(CreateLayer("HotSparks", CreateSparkMesh("HotSparks", 22, false), 1));
        renderers.Add(CreateLayer("Embers", CreateSparkMesh("Embers", 12, true), 2));
        renderers.Add(CreateLayer("ExplosionBody", CreateExplosionMesh(), 3));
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
        renderer.sharedMaterial = new Material(_shader) { name = $"{layerName} (Runtime)", hideFlags = HideFlags.HideAndDontSave };
        renderer.sharedMaterial.SetFloat(LayerId, layerType);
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
        // Convert world gravity into each layer's space so rotating a hit never rotates down.
        Vector3 gravity = target.transform.InverseTransformVector(Physics.gravity * _gravityMultiplier * _duration * _duration);
        propertyBlock.SetVector(GravityId, gravity);
        target.SetPropertyBlock(propertyBlock);
        if (target == renderers[1] || target == renderers[2])
            target.GetComponent<MeshFilter>().sharedMesh.bounds = new Bounds(gravity * 0.25f, Vector3.one * (4f + gravity.magnitude));
    }

    void OnDisable() { isPlaying = false; elapsed = 0f; }

    void OnDestroy() => ClearGeneratedLayers();

    static void DestroyLayer(MeshRenderer renderer)
    {
        if (renderer == null)
            return;
        Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        Material material = renderer.sharedMaterial;
        if (Application.isPlaying) {
            Destroy(renderer.gameObject); Destroy(mesh); Destroy(material);
        } else {
            DestroyImmediate(renderer.gameObject); DestroyImmediate(mesh); DestroyImmediate(material);
        }
    }

    static Mesh CreateFlashMesh()
    {
        var vertices = new List<Vector3>(12); var uv = new List<Vector2>(12); var triangles = new List<int>(18);
        AddFlashQuad(vertices, uv, triangles, Vector3.right, Vector3.up);
        AddFlashQuad(vertices, uv, triangles, Vector3.right, Vector3.forward);
        AddFlashQuad(vertices, uv, triangles, Vector3.up, Vector3.forward);
        var mesh = new Mesh { name = "ImpactFlash" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f); mesh.UploadMeshData(true);
        return mesh;
    }

    static void AddFlashQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles, Vector3 axisA, Vector3 axisB)
    {
        int first = vertices.Count;
        vertices.Add((-axisA - axisB) * 0.5f); vertices.Add((-axisA + axisB) * 0.5f);
        vertices.Add((axisA + axisB) * 0.5f); vertices.Add((axisA - axisB) * 0.5f);
        uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(0f, 1f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(1f, 0f));
        AddQuadTriangles(triangles, first);
    }

    static Mesh CreateSparkMesh(string meshName, int sparkCount, bool embers)
    {
        var vertices = new List<Vector3>(sparkCount * 8); var uv = new List<Vector2>(sparkCount * 8);
        var motion = new List<Vector4>(); var shape = new List<Vector4>(); var triangles = new List<int>();
        for (int i = 0; i < sparkCount; i++) {
            float seed = i * 2.3999632f + (embers ? 0.73f : 0f);
            float z = Mathf.Lerp(0.12f, 0.94f, Mathf.Abs(Mathf.Sin(seed * 1.37f)));
            float radial = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            Vector3 direction = new Vector3(Mathf.Cos(seed) * radial, Mathf.Sin(seed) * radial + 0.48f, z).normalized;
            float delay = embers ? Mathf.Lerp(0.08f, 0.24f, Mathf.Abs(Mathf.Sin(seed * 0.81f))) : Mathf.Lerp(0f, 0.09f, Mathf.Abs(Mathf.Cos(seed * 0.67f)));
            float travel = embers ? Mathf.Lerp(0.24f, 0.48f, Mathf.Abs(Mathf.Cos(seed * 1.19f))) : Mathf.Lerp(0.52f, 1.05f, Mathf.Abs(Mathf.Sin(seed * 1.91f)));
            Vector3 velocity = direction * travel * (embers ? 2.1f : 2.4f);
            Vector4 sparkMotion = new Vector4(velocity.x, velocity.y, velocity.z, delay * 0.55f);
            Vector4 sparkShape = new Vector4(embers ? 0.028f : Mathf.Lerp(0.09f, 0.17f, Mathf.Abs(Mathf.Cos(seed))),
                embers ? 0.014f : 0.016f, Mathf.Lerp(0.68f, 1f, Mathf.Abs(Mathf.Sin(seed * 1.53f))), seed);
            const int segments = 6;
            int first = vertices.Count;
            for (int j = 0; j <= segments; j++) {
                for (int side = 0; side < 2; side++) {
                    vertices.Add(Vector3.zero); uv.Add(new Vector2(j / (float)segments, side));
                    motion.Add(sparkMotion); shape.Add(sparkShape);
                }
                if (j == segments) continue;
                int k = first + j * 2;
                triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 3);
                triangles.Add(k); triangles.Add(k + 3); triangles.Add(k + 2);
            }
        }
        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetUVs(1, motion); mesh.SetUVs(2, shape); mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(new Vector3(0f, -0.25f, 0.35f), new Vector3(3f, 3f, 3f)); mesh.UploadMeshData(true);
        return mesh;
    }

    static Mesh CreateExplosionMesh()
    {
        var vertices = new List<Vector3>(); var uv = new List<Vector2>();
        var motion = new List<Vector4>(); var shape = new List<Vector4>(); var triangles = new List<int>();
        for (int i = 0; i < 7; i++) {
            float angle = i * 2.3999632f;
            AddFlashQuad(vertices, uv, triangles, Vector3.right, Vector3.up);
            for (int j = 0; j < 4; j++) {
                motion.Add(new Vector4(Mathf.Cos(angle) * 0.17f, Mathf.Sin(angle) * 0.15f, Mathf.Sin(angle * 1.7f) * 0.13f, i * 0.009f));
                shape.Add(new Vector4(0.27f + 0.06f * Mathf.Abs(Mathf.Sin(angle)), 0, 0, i * 1.71f));
            }
        }
        var mesh = new Mesh { name = "ExplosionBody" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetUVs(1, motion); mesh.SetUVs(2, shape); mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f); mesh.UploadMeshData(true);
        return mesh;
    }

    static void AddQuadTriangles(List<int> triangles, int first)
    {
        triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
        triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
    }
}
