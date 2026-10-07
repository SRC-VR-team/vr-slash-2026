using System.Collections.Generic;
using UnityEngine;

/// <summary>E-13 ドレイン発動時にプレイヤーを中心として一周する回復エフェクト。</summary>
[DisallowMultipleComponent]
public sealed class DrainEffect : MonoBehaviour, IPlayableEffect
{
    private const int BladeCount = 28;
    private const int BladeSegments = 12;
    private const int LeafCount = 16;
    private const int LeafSegments = 3;
    private const int RandomSeed = 1307;
    private const string GeneratedLayerName = "DrainEffectLayer";

    [SerializeField] private Shader _shader;
    [SerializeField, Min(0.05f)] private float _duration = 0.72f;
    [SerializeField, Min(0.01f)] private float _size = 1f;
    [SerializeField, ColorUsage(false, true)] private Color _glowColor = new Color(0.9f, 1.6f, 0.25f, 1f);
    [SerializeField, ColorUsage(false, true)] private Color _coreColor = new Color(2f, 2f, 1.3f, 1f);

    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");

    private MeshRenderer _renderer;
    private Mesh _mesh;
    private Material _runtimeMaterial;
    private MaterialPropertyBlock _propertyBlock;
    private float _elapsed;
    private bool _isPlaying;
    private bool _loggedMissingReferenceError;

    public bool IsPlaying => _isPlaying;

    private void Awake()
    {
        if (Application.isPlaying)
            EnsureCreated();
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            EnsureCreated();
            BeginPlayback();
        }
    }

    private void Update()
    {
        if (Application.isPlaying && _isPlaying)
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
        _isPlaying = false;
        _elapsed = 0f;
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
        if (_renderer != null)
            DestroyObject(_renderer.gameObject);
        DestroyObject(_mesh);
        DestroyObject(_runtimeMaterial);
        _renderer = null;
        _mesh = null;
        _runtimeMaterial = null;
    }

    private void BeginPlayback()
    {
        _elapsed = 0f;
        _isPlaying = true;
        ApplyFrame(0f);
    }

    private void AdvancePlayback(float deltaTime)
    {
        float duration = Mathf.Max(0.05f, _duration);
        _elapsed = Mathf.Min(_elapsed + Mathf.Max(0f, deltaTime), duration);
        ApplyFrame(_elapsed / duration);
        if (_elapsed < duration)
            return;

        _isPlaying = false;
        gameObject.SetActive(false);
    }

    private void ApplyFrame(float progress)
    {
        if (_renderer == null)
            return;

        _renderer.transform.localScale = Vector3.one * Mathf.Max(0.01f, _size);
        _propertyBlock ??= new MaterialPropertyBlock();
        _propertyBlock.SetFloat(ProgressId, progress);
        _propertyBlock.SetColor(GlowColorId, _glowColor);
        _propertyBlock.SetColor(CoreColorId, _coreColor);
        _renderer.SetPropertyBlock(_propertyBlock);
    }

    private void EnsureCreated()
    {
        if (_renderer != null || !gameObject.scene.IsValid())
            return;

        if (_shader == null)
        {
            if (!_loggedMissingReferenceError)
            {
                _loggedMissingReferenceError = true;
                Debug.LogError("[DrainEffect] Shader参照が未設定のため生成しません。", this);
            }
            return;
        }

        ClearGeneratedLayers();
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name == GeneratedLayerName &&
                (child.gameObject.hideFlags & HideFlags.DontSave) != 0)
            {
                DestroyObject(child.gameObject);
            }
        }

        var layer = new GameObject(GeneratedLayerName)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        layer.transform.SetParent(transform, false);
        layer.layer = gameObject.layer;

        _mesh = CreateMesh();
        _mesh.hideFlags = HideFlags.HideAndDontSave;
        layer.AddComponent<MeshFilter>().sharedMesh = _mesh;

        _runtimeMaterial = new Material(_shader)
        {
            name = "DrainEffect (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        _renderer = layer.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _runtimeMaterial;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    private void OnDisable()
    {
        _isPlaying = false;
        _elapsed = 0f;
    }

    private void OnDestroy()
    {
        ClearGeneratedLayers();
    }

    private static void DestroyObject(Object target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    private static Mesh CreateMesh()
    {
        int stripCount = BladeCount + LeafCount;
        int vertexCapacity = BladeCount * (BladeSegments + 1) * 2 + LeafCount * (LeafSegments + 1) * 2;
        var vertices = new List<Vector3>(vertexCapacity);
        var uv0 = new List<Vector2>(vertexCapacity);
        var uv1 = new List<Vector4>(vertexCapacity);
        var uv2 = new List<Vector4>(vertexCapacity);
        var uv3 = new List<Vector4>(vertexCapacity);
        var triangles = new List<int>(stripCount * BladeSegments * 6);
        var random = new System.Random(RandomSeed);

        for (int blade = 0; blade < BladeCount; blade++)
        {
            // 周回軸は上向きを中心に最大55度まで傾け、球面上の異なる帯を回らせる。
            float tilt = Mathf.Lerp(0f, 55f, Range(random, 0f, 1f)) * Mathf.Deg2Rad;
            float azimuth = Range(random, 0f, Mathf.PI * 2f);
            var axis = new Vector3(Mathf.Sin(tilt) * Mathf.Cos(azimuth), Mathf.Cos(tilt), Mathf.Sin(tilt) * Mathf.Sin(azimuth));
            float latitude = Range(random, -0.75f, 0.75f);
            float delay = (float)blade / BladeCount * 0.42f + Range(random, 0f, 0.03f);
            float life = Mathf.Min(Range(random, 0.5f, 0.58f), 1f - delay);
            var shape = new Vector4(Range(random, 0.5f, 0.6f), Range(random, 1.1f, 1.6f), Range(random, 0.04f, 0.058f), 0f);
            var motion = new Vector4(Range(random, 0f, Mathf.PI * 2f), Range(random, 1.8f, 2.8f), delay, life);
            AddStrip(vertices, uv0, uv1, uv2, uv3, triangles, BladeSegments, new Vector4(axis.x, axis.y, axis.z, latitude), motion, shape);
        }

        for (int leaf = 0; leaf < LeafCount; leaf++)
        {
            Vector3 direction = RandomUnitVector(random);
            float delay = Range(random, 0.2f, 0.55f);
            float life = Mathf.Min(Range(random, 0.3f, 0.42f), 1f - delay);
            var shape = new Vector4(Range(random, 0.5f, 0.6f), Range(random, 0.07f, 0.11f), Range(random, 0.012f, 0.018f), 1f);
            var motion = new Vector4(0f, Range(random, 0.25f, 0.45f), delay, life);
            AddStrip(vertices, uv0, uv1, uv2, uv3, triangles, LeafSegments, direction, motion, shape);
        }

        var mesh = new Mesh { name = "DrainEffect" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv0);
        mesh.SetUVs(1, uv1);
        mesh.SetUVs(2, uv2);
        mesh.SetUVs(3, uv3);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(new Vector3(0f, 0.25f, 0f), new Vector3(4f, 4f, 4f));
        mesh.UploadMeshData(true);
        return mesh;
    }

    private static void AddStrip(
        List<Vector3> vertices,
        List<Vector2> uv0,
        List<Vector4> uv1,
        List<Vector4> uv2,
        List<Vector4> uv3,
        List<int> triangles,
        int segments,
        Vector4 orientation,
        Vector4 motion,
        Vector4 shape)
    {
        int first = vertices.Count;
        for (int i = 0; i <= segments; i++)
        {
            float along = (float)i / segments;
            for (int side = 0; side < 2; side++)
            {
                vertices.Add(Vector3.zero);
                uv0.Add(new Vector2(along, side == 0 ? -1f : 1f));
                uv1.Add(orientation);
                uv2.Add(motion);
                uv3.Add(shape);
            }
        }

        for (int i = 0; i < segments; i++)
        {
            int a = first + i * 2;
            triangles.Add(a);
            triangles.Add(a + 1);
            triangles.Add(a + 3);
            triangles.Add(a);
            triangles.Add(a + 3);
            triangles.Add(a + 2);
        }
    }

    private static float Range(System.Random random, float min, float max)
    {
        return min + (float)random.NextDouble() * (max - min);
    }

    private static Vector3 RandomUnitVector(System.Random random)
    {
        float y = Range(random, -0.6f, 0.9f);
        float angle = Range(random, 0f, Mathf.PI * 2f);
        float horizontal = Mathf.Sqrt(1f - y * y);
        return new Vector3(Mathf.Cos(angle) * horizontal, y, Mathf.Sin(angle) * horizontal);
    }
}
