using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>E-9: ショットガンのマズルエフェクト。</summary>
[DisallowMultipleComponent]
public sealed class ShotgunMuzzleEffect : MonoBehaviour, IPlayableEffect
{
    const int LayerCount = 4;

    [SerializeField, FormerlySerializedAs("effectShader")] private Shader _shader;
    [SerializeField, Min(0.01f), FormerlySerializedAs("duration")] private float _duration = 0.18f;
    [SerializeField, Min(0.01f), FormerlySerializedAs("size")] private float _size = 1.0f;
    [SerializeField, FormerlySerializedAs("glowColor")] private Color _glowColor = new Color(1f, 0.1f, 0.008f, 0.3f);
    [SerializeField, FormerlySerializedAs("flameColor")] private Color _flameColor = new Color(1f, 0.32f, 0.018f, 0.88f);
    [SerializeField, FormerlySerializedAs("coreColor")] private Color _coreColor = new Color(2.3f, 1.45f, 0.62f, 0.88f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    static readonly int SeedId = Shader.PropertyToID("_Seed");
    readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
    MaterialPropertyBlock propertyBlock;
    float elapsed;
    bool isPlaying;
    int shotIndex;
    bool loggedMissingReferenceError;

    public bool IsPlaying => isPlaying;

    void OnDisable()
    {
        isPlaying = false;
        elapsed = 0f;
    }

    void Awake() => EnsureCreated();

    void Update()
    {
        if (!Application.isPlaying || !isPlaying)
            return;

        float playDuration = Mathf.Max(0.01f, _duration);
        elapsed = Mathf.Min(elapsed + Time.deltaTime, playDuration);
        ApplyFrame(elapsed / playDuration);
        if (elapsed >= playDuration)
        {
            isPlaying = false;
            gameObject.SetActive(false);
        }
    }

    public void Play()
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        EnsureCreated();
        if (!HasCreatedLayers())
            return;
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
        shotIndex = (shotIndex + 1) % 1024;
        ApplyFrame(0f);
    }

    void ApplyFrame(float progress)
    {
        if (renderers.Count != LayerCount)
            return;

        for (int i = 0; i < renderers.Count; i++)
        {
            // 火花は少し小さくし、遠くへ広がる前に消す。
            float fadeProgress = i == 3 ? Mathf.Clamp01(progress * 3.6f) : progress;
            renderers[i].transform.localScale = Vector3.one * (_size * (i == 3 ? 0.7f : 1f));
            renderers[i].transform.localRotation = Quaternion.AngleAxis(shotIndex * 137.508f, Vector3.forward);
            Color color = i switch
            {
                0 => _glowColor,
                1 => _coreColor,
                2 => _flameColor,
                _ => _coreColor
            };
            float end = i switch { 0 => 0.65f, 1 => 0.3f, 2 => 0.8f, _ => 1f };
            float decay = i == 3 ? 0.3f : 0.06f;
            color.a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(decay, end, fadeProgress));
            if (i == 0) color.a *= 0.42f;
            if (i == 1) color.a *= 0.72f;
            propertyBlock.SetColor(BaseColorId, color);
            propertyBlock.SetFloat(ProgressId, progress);
            propertyBlock.SetFloat(SeedId, shotIndex * 0.618034f);
            renderers[i].SetPropertyBlock(propertyBlock);
        }
    }

    void EnsureCreated()
    {
        if (_shader == null)
        {
            if (!loggedMissingReferenceError)
            {
                loggedMissingReferenceError = true;
                Debug.LogError("[ShotgunMuzzleEffect] _shader 参照が未設定のため生成しません。", this);
            }
            return;
        }

        bool isTransientRuntimeObject = gameObject.hideFlags == HideFlags.HideAndDontSave;
        if (!gameObject.scene.IsValid() && !isTransientRuntimeObject)
            return;
#if UNITY_EDITOR
        if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this))
            return;
#endif

        // Prefab assets must not acquire transient children during loading or import.
        if (HasCreatedLayers())
            return;

        ClearGeneratedLayers();
        propertyBlock = new MaterialPropertyBlock();
        renderers.Add(CreateLayer("WarmGlow", CreateFlashMesh("WarmGlow", 0.72f), 0));
        renderers.Add(CreateLayer("WhiteFlash", CreateFlashMesh("WhiteFlash", 0.42f), 1));
        renderers.Add(CreateLayer("ForwardFlame", CreateForwardMesh(), 2));
        renderers.Add(CreateLayer("Sparks", CreateSparkMesh(), 3));
    }

    bool HasCreatedLayers()
    {
        if (renderers.Count != LayerCount)
            return false;
        for (int i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] == null)
                return false;
        }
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
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return renderer;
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

    static Mesh CreateFlashMesh(string meshName, float radius)
    {
        const int planes = 3;
        var vertices = new Vector3[planes * 4];
        var uv = new Vector2[vertices.Length];
        var normals = new Vector3[vertices.Length];
        var triangles = new int[planes * 6];
        for (int i = 0; i < planes; i++)
        {
            Vector3 right = i == 2 ? Vector3.forward * 0.7f : Vector3.right;
            Vector3 up = i == 1 ? Vector3.forward * 0.7f : Vector3.up;
            Vector3 center = Vector3.forward * radius * 0.7f;
            int vertex = i * 4;
            vertices[vertex] = center - (right + up) * radius;
            vertices[vertex + 1] = center + (right - up) * radius;
            vertices[vertex + 2] = center + (right + up) * radius;
            vertices[vertex + 3] = center + (up - right) * radius;
            uv[vertex] = new Vector2(0, 0);
            uv[vertex + 1] = new Vector2(1, 0);
            uv[vertex + 2] = new Vector2(1, 1);
            uv[vertex + 3] = new Vector2(0, 1);
            for (int j = 0; j < 4; j++) normals[vertex + j] = Vector3.Cross(right, up).normalized;
            int triangle = i * 6;
            triangles[triangle] = vertex;
            triangles[triangle + 1] = vertex + 1;
            triangles[triangle + 2] = vertex + 2;
            triangles[triangle + 3] = vertex;
            triangles[triangle + 4] = vertex + 2;
            triangles[triangle + 5] = vertex + 3;
        }
        var mesh = new Mesh { name = meshName, vertices = vertices, uv = uv, normals = normals, triangles = triangles };
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh CreateForwardMesh()
    {
        const int planes = 3;
        var vertices = new Vector3[planes * 4];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[planes * 6];
        var normals = new Vector3[vertices.Length];
        var motion = new List<Vector4>(vertices.Length);
        for (int i = 0; i < planes; i++)
        {
            float angle = i * Mathf.PI / planes;
            Vector3 side = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            int vertex = i * 4;
            vertices[vertex] = -side * 0.62f;
            vertices[vertex + 1] = side * 0.62f;
            vertices[vertex + 2] = side * 0.62f + Vector3.forward * (1.7f + i * 0.13f);
            vertices[vertex + 3] = -side * 0.62f + Vector3.forward * (1.7f + i * 0.13f);
            for (int j = 0; j < 4; j++)
            {
                normals[vertex + j] = Vector3.Cross(side, Vector3.forward).normalized;
                motion.Add(new Vector4(0, 0, 0, i * 2.73f));
            }
            uv[vertex] = new Vector2(0f, 0f);
            uv[vertex + 1] = new Vector2(0f, 1f);
            uv[vertex + 2] = new Vector2(1f, 1f);
            uv[vertex + 3] = new Vector2(1f, 0f);
            int triangle = i * 6;
            triangles[triangle] = vertex;
            triangles[triangle + 1] = vertex + 1;
            triangles[triangle + 2] = vertex + 2;
            triangles[triangle + 3] = vertex;
            triangles[triangle + 4] = vertex + 2;
            triangles[triangle + 5] = vertex + 3;
        }
        var mesh = new Mesh { name = "ForwardFlame", vertices = vertices, uv = uv, normals = normals, triangles = triangles };
        mesh.SetUVs(1, motion);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh CreateSparkMesh()
    {
        const int count = 17;
        var vertices = new Vector3[count * 8];
        var uv = new Vector2[vertices.Length];
        var motion = new List<Vector4>(vertices.Length);
        var triangles = new int[count * 12];
        for (int i = 0; i < count; i++)
        {
            float seed = i * 2.39996f;
            float spread = 0.38f + 0.72f * Mathf.Abs(Mathf.Sin(seed * 1.71f));
            Vector3 direction = new Vector3(Mathf.Cos(seed) * spread, Mathf.Sin(seed) * spread, 0.5f + 0.5f * Mathf.Abs(Mathf.Cos(seed))).normalized;
            Vector3 sideAxis = Vector3.Cross(direction, Vector3.up).normalized;
            Vector3 center = direction * (0.09f + 0.18f * Mathf.Abs(Mathf.Sin(seed)));
            float length = 0.08f + 0.24f * Mathf.Pow(Mathf.Abs(Mathf.Cos(seed * 1.7f)), 3f);
            for (int plane = 0; plane < 2; plane++)
            {
                Vector3 side = (plane == 0 ? sideAxis : Vector3.Cross(direction, sideAxis)) * (0.008f + 0.009f * Mathf.Abs(Mathf.Sin(seed)));
                int vertex = i * 8 + plane * 4;
                vertices[vertex] = center - side;
                vertices[vertex + 1] = center + side;
                vertices[vertex + 2] = center + direction * length + side;
                vertices[vertex + 3] = center + direction * length - side;
                uv[vertex] = new Vector2(0f, 0f);
                uv[vertex + 1] = new Vector2(0f, 1f);
                uv[vertex + 2] = new Vector2(1f, 1f);
                uv[vertex + 3] = new Vector2(1f, 0f);
                for (int j = 0; j < 4; j++)
                    motion.Add(new Vector4(direction.x, direction.y, direction.z, Mathf.Abs(Mathf.Sin(seed * 3.1f))));
                int triangle = i * 12 + plane * 6;
                triangles[triangle] = vertex;
                triangles[triangle + 1] = vertex + 1;
                triangles[triangle + 2] = vertex + 2;
                triangles[triangle + 3] = vertex;
                triangles[triangle + 4] = vertex + 2;
                triangles[triangle + 5] = vertex + 3;
            }
        }
        var mesh = new Mesh { name = "MuzzleSparks", vertices = vertices, uv = uv, triangles = triangles };
        mesh.SetUVs(1, motion);
        mesh.bounds = new Bounds(Vector3.forward, new Vector3(4f, 4f, 6f));
        return mesh;
    }
}
