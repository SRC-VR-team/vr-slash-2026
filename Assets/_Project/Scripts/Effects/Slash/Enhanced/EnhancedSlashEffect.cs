using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>E-2 HP低下時の強化斬撃エフェクト。</summary>
[DisallowMultipleComponent]
public sealed class EnhancedSlashEffect : MonoBehaviour, IPlayableEffect
{
    const int LayerCount = 6;

    [SerializeField, FormerlySerializedAs("slashShader")] private Shader _shader;
    [SerializeField, Min(0.01f), FormerlySerializedAs("duration")] private float _duration = 0.38f;
    [SerializeField, Min(0.01f), FormerlySerializedAs("radius")] private float _size = 1.15f;
    [SerializeField, Range(1f, 360f)] private float _arcDegrees = 318f;
    [SerializeField, FormerlySerializedAs("glowColor")] private Color _glowColor = new Color(1f, 0.12f, 0.015f, 0.65f);
    [SerializeField, FormerlySerializedAs("slashColor")] private Color _slashColor = new Color(1f, 0.38f, 0.045f, 1f);
    [SerializeField, FormerlySerializedAs("coreColor")] private Color _coreColor = new Color(1f, 0.88f, 0.55f, 1f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
    MaterialPropertyBlock propertyBlock;
    float elapsed;
    bool isPlaying;
    bool loggedMissingReferenceError;

    public bool IsPlaying => isPlaying;

    /// <summary>呼び出し側が剣の振り幅に合わせて弧の角度を決める。</summary>
    public void SetArcDegrees(float degrees)
    {
        float clamped = Mathf.Clamp(degrees, 1f, 360f);
        if (Mathf.Approximately(_arcDegrees, clamped))
            return;

        _arcDegrees = clamped;
        if (HasCreatedLayers())
        {
            ClearGeneratedLayers();
            EnsureCreated();
        }
    }

    void Awake() => EnsureCreated();

    void OnEnable()
    {
        if (!Application.isPlaying)
            return;

        EnsureCreated();
        BeginPlayback();
    }

    void OnDisable()
    {
        isPlaying = false;
        elapsed = 0f;
    }

    void Update()
    {
        if (!Application.isPlaying || !isPlaying)
        {
            return;
        }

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

    void ApplyFrame(float progress)
    {
        if (renderers.Count != LayerCount)
            return;

        // Animate the generated layers so the caller's placement and scale are preserved.
        float scale = _size * Mathf.Lerp(0.92f, 1.08f, 1f - Mathf.Pow(1f - progress, 3f));
        for (int i = 0; i < renderers.Count; i++)
            renderers[i].transform.localScale = Vector3.one * scale;

        SetColor(renderers[0], _glowColor, progress, 1f);
        SetColor(renderers[1], _slashColor, progress, 1f);
        SetColor(renderers[2], new Color(_coreColor.r * 2.4f, _coreColor.g * 2.4f, _coreColor.b * 2.4f, _coreColor.a), progress, 1f);
        SetColor(renderers[3], _slashColor, progress, 0.5f);
        SetColor(renderers[4], _glowColor, progress, 0.75f);
        SetColor(renderers[5], _coreColor, progress, 0.9f);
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
                Debug.LogError("[EnhancedSlashEffect] Shader 参照が未設定のため生成しません。", this);
            }
            return;
        }

        ClearGeneratedLayers();
        propertyBlock = new MaterialPropertyBlock();
        renderers.Add(CreateLayer("WideGlow", CreateRibbonMesh("WideGlow", 0.935f, 0.23f, _arcDegrees * 1.0063f, 96), -0.015f, 0));
        renderers.Add(CreateLayer("MainSlash", CreateRibbonMesh("MainSlash", 0.72f, 0.58f, _arcDegrees, 96), 0f, 1));
        renderers.Add(CreateLayer("WhiteCore", CreateRibbonMesh("WhiteCore", 0.962f, 0.06f, _arcDegrees, 96), -0.005f, 2));
        renderers.Add(CreateLayer("InnerTrail", CreateRibbonMesh("InnerTrail", 0.7f, 0.045f, _arcDegrees * 0.6604f, 80), 0.01f, 3, -32f));
        renderers.Add(CreateLayer("OuterTrail", CreateRibbonMesh("OuterTrail", 1.015f, 0.012f, _arcDegrees * 0.8019f, 80), 0.015f, 3, 8f));
        renderers.Add(CreateLayer("Sparks", CreateSparkMesh(_arcDegrees), 0.02f, 4));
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

    MeshRenderer CreateLayer(string layerName, Mesh mesh, float zOffset, int layerType, float zRotation = 0f)
    {
        var layer = new GameObject(layerName) { hideFlags = HideFlags.HideAndDontSave };
        layer.transform.SetParent(transform, false);
        layer.transform.localPosition = new Vector3(0f, 0f, zOffset);
        layer.transform.localRotation = Quaternion.Euler(0f, 0f, zRotation);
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

    void SetColor(MeshRenderer target, Color color, float progress, float alpha)
    {
        color.a *= alpha;
        propertyBlock.SetColor(BaseColorId, color);
        propertyBlock.SetFloat(ProgressId, progress);
        target.SetPropertyBlock(propertyBlock);
    }

    void OnDestroy()
    {
        ClearGeneratedLayers();
    }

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

    static Mesh CreateRibbonMesh(string meshName, float centerRadius, float width, float degrees, int segments)
    {
        const int rings = 9;
        var mesh = new Mesh { name = meshName };
        var vertices = new Vector3[(segments + 1) * rings];
        var colors = new Color[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[segments * (rings - 1) * 6];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float angle = Mathf.Lerp(-degrees * 0.5f, degrees * 0.5f, t) * Mathf.Deg2Rad;
            float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), 0.7f) * Mathf.Lerp(0.2f, 1.2f, t);
            Vector3 direction = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
            for (int j = 0; j < rings; j++)
            {
                float v = j / (float)(rings - 1);
                int vertex = i * rings + j;
                // Keep the outer cutting edge circular and taper toward it from the inside.
                float distance = centerRadius + width * 0.5f - width * taper * (1f - v);
                vertices[vertex] = direction * distance;
                colors[vertex] = Color.white;
                uv[vertex] = new Vector2(t, v);
                if (i == segments || j == rings - 1)
                    continue;
                int triangle = (i * (rings - 1) + j) * 6;
                triangles[triangle] = vertex;
                triangles[triangle + 1] = vertex + 1;
                triangles[triangle + 2] = vertex + rings + 1;
                triangles[triangle + 3] = vertex;
                triangles[triangle + 4] = vertex + rings + 1;
                triangles[triangle + 5] = vertex + rings;
            }
        }
        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    static Mesh CreateSparkMesh(float arcDegrees)
    {
        const int sparkCount = 28;
        var mesh = new Mesh { name = "SlashSparks" };
        var vertices = new Vector3[sparkCount * 4];
        var colors = new Color[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var motion = new List<Vector4>(vertices.Length);
        var triangles = new int[sparkCount * 6];
        for (int i = 0; i < sparkCount; i++)
        {
            float seed = i * 2.39996f;
            float t = (i + 0.35f) / sparkCount;
            float angle = Mathf.Lerp(-arcDegrees * 0.5f, arcDegrees * 0.5f, t) * Mathf.Deg2Rad;
            float length = 0.025f + 0.045f * Mathf.Abs(Mathf.Sin(seed));
            float width = 0.002f + 0.003f * Mathf.Abs(Mathf.Cos(seed));
            Vector3 radial = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
            Vector3 tangent = new Vector3(radial.y, -radial.x, 0f);
            Vector3 direction = (tangent + radial * 0.65f).normalized;
            Vector3 side = new Vector3(-direction.y, direction.x, 0f);
            Vector3 center = radial * (0.96f + 0.09f * Mathf.Sin(seed * 1.7f));
            Vector3 velocity = direction * (0.3f + 0.5f * Mathf.Abs(Mathf.Sin(seed * 1.3f)));
            int vertex = i * 4;
            vertices[vertex] = center - direction * length - side * width;
            vertices[vertex + 1] = center - direction * length + side * width;
            vertices[vertex + 2] = center + direction * length + side * width;
            vertices[vertex + 3] = center + direction * length - side * width;
            uv[vertex] = new Vector2(0, 0);
            uv[vertex + 1] = new Vector2(0, 1);
            uv[vertex + 2] = new Vector2(1, 1);
            uv[vertex + 3] = new Vector2(1, 0);
            for (int j = 0; j < 4; j++)
            {
                colors[vertex + j] = Color.white;
                motion.Add(new Vector4(velocity.x, velocity.y, t * 0.22f, 0f));
            }
            int triangle = i * 6;
            triangles[triangle] = vertex;
            triangles[triangle + 1] = vertex + 1;
            triangles[triangle + 2] = vertex + 2;
            triangles[triangle + 3] = vertex;
            triangles[triangle + 4] = vertex + 2;
            triangles[triangle + 5] = vertex + 3;
        }
        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.uv = uv;
        mesh.SetUVs(1, motion);
        mesh.triangles = triangles;
        // Include vertex-shader spark travel in the CPU-side culling bounds.
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(4f, 4f, 0.1f));
        mesh.UploadMeshData(true);
        return mesh;
    }
}

