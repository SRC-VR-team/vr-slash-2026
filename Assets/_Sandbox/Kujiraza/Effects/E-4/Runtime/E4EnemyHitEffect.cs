using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class E4EnemyHitEffect : MonoBehaviour
{
    const int LayerCount = 3;

    [SerializeField] Shader hitShader;
    [SerializeField, Min(0.01f)] float duration = 0.42f;
    [SerializeField, Min(0.01f)] float radius = 0.65f;
    [SerializeField] Color flashColor = new Color(2.1f, 0.32f, 0.015f, 0.52f);
    [SerializeField] Color sparkColor = new Color(2.4f, 0.28f, 0.01f, 1f);
    [SerializeField] Color emberColor = new Color(1.6f, 0.12f, 0.005f, 0.8f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
    MaterialPropertyBlock propertyBlock;
    float elapsed;
    bool isPlaying;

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
        float playDuration = Mathf.Max(0.01f, duration);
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
        renderers[0].transform.localScale = Vector3.one * radius * 0.5f;
        renderers[1].transform.localScale = Vector3.one * radius;
        renderers[2].transform.localScale = Vector3.one * radius;
        SetLayerProperties(renderers[0], flashColor, progress);
        SetLayerProperties(renderers[1], sparkColor, progress);
        SetLayerProperties(renderers[2], emberColor, progress);
    }

    void EnsureCreated()
    {
        if (HasCreatedLayers() || hitShader == null || !gameObject.scene.IsValid())
            return;
        ClearGeneratedLayers();
        propertyBlock = new MaterialPropertyBlock();
        renderers.Add(CreateLayer("ImpactFlash", CreateFlashMesh(), 0));
        renderers.Add(CreateLayer("HotSparks", CreateSparkMesh("HotSparks", 22, false), 1));
        renderers.Add(CreateLayer("Embers", CreateSparkMesh("Embers", 12, true), 2));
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
        renderer.sharedMaterial = new Material(hitShader) { name = $"{layerName} (Runtime)", hideFlags = HideFlags.HideAndDontSave };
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
        target.SetPropertyBlock(propertyBlock);
    }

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
        var motion = new List<Vector4>(sparkCount * 8); var triangles = new List<int>(sparkCount * 12);
        for (int i = 0; i < sparkCount; i++) {
            float seed = i * 2.3999632f + (embers ? 0.73f : 0f);
            float z = Mathf.Lerp(0.12f, 0.94f, Mathf.Abs(Mathf.Sin(seed * 1.37f)));
            float radial = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            Vector3 direction = new Vector3(Mathf.Cos(seed) * radial, Mathf.Sin(seed) * radial, z).normalized;
            float delay = embers ? Mathf.Lerp(0.08f, 0.24f, Mathf.Abs(Mathf.Sin(seed * 0.81f))) : Mathf.Lerp(0f, 0.09f, Mathf.Abs(Mathf.Cos(seed * 0.67f)));
            float travel = embers ? Mathf.Lerp(0.24f, 0.48f, Mathf.Abs(Mathf.Cos(seed * 1.19f))) : Mathf.Lerp(0.52f, 1.05f, Mathf.Abs(Mathf.Sin(seed * 1.91f)));
            float start = embers ? 0.025f : 0.04f;
            float length = embers ? Mathf.Lerp(0.018f, 0.045f, Mathf.Abs(Mathf.Sin(seed * 1.53f))) : Mathf.Lerp(0.11f, 0.25f, Mathf.Abs(Mathf.Cos(seed * 1.11f)));
            float width = embers ? 0.012f : 0.018f;
            Vector4 sparkMotion = new Vector4(direction.x * travel, direction.y * travel, direction.z * travel, delay);
            Vector3 reference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.82f ? Vector3.right : Vector3.up;
            Vector3 sideA = Vector3.Cross(direction, reference).normalized * width;
            Vector3 sideB = Vector3.Cross(direction, sideA.normalized).normalized * width;
            AddSparkRibbon(vertices, uv, motion, triangles, direction, sideA, start, length, sparkMotion);
            AddSparkRibbon(vertices, uv, motion, triangles, direction, sideB, start, length, sparkMotion);
        }
        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetUVs(1, motion); mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(new Vector3(0f, -0.25f, 0.35f), new Vector3(3f, 3f, 3f)); mesh.UploadMeshData(true);
        return mesh;
    }

    static void AddSparkRibbon(List<Vector3> vertices, List<Vector2> uv, List<Vector4> motion, List<int> triangles, Vector3 direction, Vector3 side, float start, float length, Vector4 sparkMotion)
    {
        int first = vertices.Count; Vector3 tail = direction * start; Vector3 tip = direction * (start + length);
        vertices.Add(tail - side); vertices.Add(tail + side); vertices.Add(tip + side * 0.32f); vertices.Add(tip - side * 0.32f);
        uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(0f, 1f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(1f, 0f));
        for (int i = 0; i < 4; i++) motion.Add(sparkMotion);
        AddQuadTriangles(triangles, first);
    }

    static void AddQuadTriangles(List<int> triangles, int first)
    {
        triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
        triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
    }
}
