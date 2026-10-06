using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// E-14 斬撃のヒットエフェクト。閃光・斬撃方向の細い線・扇状の火花・残り火を1メッシュ1描画で表示する。
/// 呼び出し側は transform を命中点に置き、ローカル +Y を斬撃の進行方向、ローカル -Z を敵表面の外向きにしてから Play() する。
/// </summary>
[DisallowMultipleComponent]
public sealed class EnemySlashHitEffect : MonoBehaviour, IPlayableEffect
{
    const int SparkCount = 34;
    const int EmberCount = 42;
    const float KindFlash = 0f;
    const float KindLineCore = 1f;
    const float KindLineGlow = 2f;
    const float KindSpark = 3f;
    const float KindEmber = 4f;
    const string GeneratedLayerName = "SlashHit";

    [SerializeField] private Shader _shader;
    [SerializeField, Min(0.05f)] private float _duration = 0.6f;
    [SerializeField, Min(0.01f)] private float _size = 0.45f;
    [SerializeField, Min(0.01f)] private float _lineLength = 1.3f;
    [SerializeField] private Color _coreColor = new Color(4.2f, 2.9f, 1.7f, 1f);
    [SerializeField] private Color _glowColor = new Color(2.4f, 0.62f, 0.1f, 1f);
    [SerializeField] private Color _sparkColor = new Color(3.4f, 1.75f, 0.55f, 1f);
    [SerializeField] private Color _emberColor = new Color(2.6f, 0.95f, 0.18f, 1f);

    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int LineHalfLengthId = Shader.PropertyToID("_LineHalfLength");
    static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    static readonly int SparkColorId = Shader.PropertyToID("_SparkColor");
    static readonly int EmberColorId = Shader.PropertyToID("_EmberColor");

    MeshRenderer _renderer;
    Mesh _mesh;
    Material _runtimeMaterial;
    MaterialPropertyBlock _propertyBlock;
    float _elapsed;
    bool _isPlaying;
    bool _loggedMissingReferenceError;

    public bool IsPlaying => _isPlaying;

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

    /// <summary>斬撃方向と命中面の法線から向きを決めて再生する。位置は呼び出し側が先に設定する。</summary>
    public void Play(Vector3 slashDirection, Vector3 surfaceNormal)
    {
        if (slashDirection.sqrMagnitude > 1e-8f)
        {
            Vector3 up = slashDirection.normalized;
            Vector3 inward = Vector3.ProjectOnPlane(-surfaceNormal, up);
            if (inward.sqrMagnitude < 1e-6f)
                inward = Vector3.ProjectOnPlane(transform.forward, up);
            if (inward.sqrMagnitude < 1e-6f)
                inward = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (inward.sqrMagnitude < 1e-6f)
                inward = Vector3.ProjectOnPlane(Vector3.right, up);
            transform.rotation = Quaternion.LookRotation(inward.normalized, up);
        }

        Play();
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

    void BeginPlayback()
    {
        _elapsed = 0f;
        _isPlaying = true;
        ApplyFrame(0f);
    }

    void AdvancePlayback(float deltaTime)
    {
        float duration = Mathf.Max(0.05f, _duration);
        _elapsed = Mathf.Min(_elapsed + Mathf.Max(0f, deltaTime), duration);
        ApplyFrame(_elapsed / duration);
        if (_elapsed < duration)
            return;

        _isPlaying = false;
        gameObject.SetActive(false);
    }

    void ApplyFrame(float progress)
    {
        if (_renderer == null)
            return;

        float size = Mathf.Max(0.01f, _size);
        _renderer.transform.localScale = Vector3.one * size;
        _propertyBlock ??= new MaterialPropertyBlock();
        _propertyBlock.SetFloat(ProgressId, progress);
        _propertyBlock.SetFloat(LineHalfLengthId, _lineLength * 0.5f / size);
        _propertyBlock.SetColor(CoreColorId, _coreColor);
        _propertyBlock.SetColor(GlowColorId, _glowColor);
        _propertyBlock.SetColor(SparkColorId, _sparkColor);
        _propertyBlock.SetColor(EmberColorId, _emberColor);
        _renderer.SetPropertyBlock(_propertyBlock);
    }

    void EnsureCreated()
    {
        if (_renderer != null || !gameObject.scene.IsValid())
            return;

        if (_shader == null)
        {
            if (!_loggedMissingReferenceError)
            {
                _loggedMissingReferenceError = true;
                Debug.LogError("[EnemySlashHitEffect] Shader 参照が未設定のため生成しません。", this);
            }

            return;
        }

        ClearGeneratedLayers();
        // Instantiate で複製された生成済みの子は参照を持たないため、作り直す前に取り除く。
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name == GeneratedLayerName && (child.gameObject.hideFlags & HideFlags.DontSave) != 0)
                DestroyObject(child.gameObject);
        }

        var layer = new GameObject(GeneratedLayerName) { hideFlags = HideFlags.HideAndDontSave };
        layer.transform.SetParent(transform, false);
        layer.layer = gameObject.layer;

        _mesh = CreateMesh();
        _mesh.hideFlags = HideFlags.HideAndDontSave;
        layer.AddComponent<MeshFilter>().sharedMesh = _mesh;

        _runtimeMaterial = new Material(_shader)
        {
            name = "EnemySlashHit (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        _renderer = layer.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _runtimeMaterial;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    void OnDisable()
    {
        _isPlaying = false;
        _elapsed = 0f;
    }

    void OnDestroy()
    {
        ClearGeneratedLayers();
    }

    static void DestroyObject(Object target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    // 頂点属性: uv0 = (コーナーu, コーナーv, 種類, 乱数), uv1 = 速度xyz + 開始時刻, uv2 = 寿命・太さ・長さ・減衰
    static Mesh CreateMesh()
    {
        int quadCount = 3 + SparkCount + EmberCount;
        var vertices = new List<Vector3>(quadCount * 4);
        var uv0 = new List<Vector4>(quadCount * 4);
        var uv1 = new List<Vector4>(quadCount * 4);
        var uv2 = new List<Vector4>(quadCount * 4);
        var triangles = new List<int>(quadCount * 6);

        AddQuad(vertices, uv0, uv1, uv2, triangles, KindFlash, 0f, Vector4.zero, Vector4.zero);
        AddQuad(vertices, uv0, uv1, uv2, triangles, KindLineGlow, 0f, Vector4.zero, Vector4.zero);
        AddQuad(vertices, uv0, uv1, uv2, triangles, KindLineCore, 0f, Vector4.zero, Vector4.zero);

        var random = new System.Random(1403);
        for (int i = 0; i < SparkCount; i++)
        {
            // 大半は斬撃方向 (+Y) を中心とした扇へ、一部は広い角度に散らす。
            bool stray = i % 6 == 5;
            float halfAngle = stray ? 150f : 58f;
            float angle = Range(random, -halfAngle, halfAngle) * Mathf.Deg2Rad;
            float depth = Range(random, -0.75f, 0.25f);
            Vector3 direction = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), depth).normalized;
            float speed = stray ? Range(random, 3.5f, 6f) : Range(random, 5.5f, 10.5f);
            float start = Range(random, 0f, 0.025f);
            float life = stray ? Range(random, 0.12f, 0.2f) : Range(random, 0.16f, 0.3f);
            float width = Range(random, 0.007f, 0.015f);
            float trail = Range(random, 0.04f, 0.065f);
            float drag = Range(random, 5.5f, 8f);
            AddQuad(vertices, uv0, uv1, uv2, triangles, KindSpark, (float)random.NextDouble(),
                new Vector4(direction.x * speed, direction.y * speed, direction.z * speed, start),
                new Vector4(life, width, trail, drag));
        }

        for (int i = 0; i < EmberCount; i++)
        {
            float angle = Range(random, -75f, 75f) * Mathf.Deg2Rad;
            float depth = Range(random, -0.8f, 0.3f);
            Vector3 direction = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), depth).normalized;
            float speed = Range(random, 1.6f, 5.2f);
            float start = Range(random, 0.02f, 0.11f);
            float life = Range(random, 0.22f, 0.46f);
            float width = Range(random, 0.012f, 0.026f);
            float drag = Range(random, 2.5f, 4.5f);
            AddQuad(vertices, uv0, uv1, uv2, triangles, KindEmber, (float)random.NextDouble(),
                new Vector4(direction.x * speed, direction.y * speed, direction.z * speed, start),
                new Vector4(life, width, 0f, drag));
        }

        var mesh = new Mesh { name = "EnemySlashHit" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv0);
        mesh.SetUVs(1, uv1);
        mesh.SetUVs(2, uv2);
        mesh.SetTriangles(triangles, 0);
        // 線と閃光は頂点シェーダーで広げるため、表示範囲を大きく取る。
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 12f);
        mesh.UploadMeshData(true);
        return mesh;
    }

    static void AddQuad(
        List<Vector3> vertices,
        List<Vector4> uv0,
        List<Vector4> uv1,
        List<Vector4> uv2,
        List<int> triangles,
        float kind,
        float seed,
        Vector4 motion,
        Vector4 shape)
    {
        int first = vertices.Count;
        for (int i = 0; i < 4; i++)
        {
            float u = i == 2 || i == 3 ? 1f : 0f;
            float v = i == 1 || i == 2 ? 1f : 0f;
            vertices.Add(Vector3.zero);
            uv0.Add(new Vector4(u, v, kind, seed));
            uv1.Add(motion);
            uv2.Add(shape);
        }

        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }

    static float Range(System.Random random, float min, float max)
    {
        return min + (float)random.NextDouble() * (max - min);
    }
}
