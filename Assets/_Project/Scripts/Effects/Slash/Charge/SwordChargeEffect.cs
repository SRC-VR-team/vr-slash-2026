using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>E-10 剣のチャージエフェクト。</summary>
[DisallowMultipleComponent]
public sealed class SwordChargeEffect : MonoBehaviour, IPlayableEffect
{
    const int LayerCount = 3;
    const int ChargeParticleCount = 40;
    const int ChargeRayCount = 36;
    const int CompletionSparkCount = 16;

    enum PlaybackStage
    {
        Charge,
        Completion
    }

    [FormerlySerializedAs("effectShader"), SerializeField] private Shader _shader;
    [FormerlySerializedAs("chargeDuration"), SerializeField, Min(0.05f)] private float _chargeDuration = 1f;
    [FormerlySerializedAs("completionDuration"), SerializeField, Min(0.05f)] private float _completionDuration = 0.8f;
    [FormerlySerializedAs("radius"), SerializeField, Min(0.05f)] private float _size = 0.48f;
    [FormerlySerializedAs("particleColor"), SerializeField] private Color _particleColor = new Color(1.3f, 1.22f, 1.05f, 0.85f);
    [FormerlySerializedAs("chargeRayColor"), SerializeField] private Color _chargeRayColor = new Color(1.5f, 1.45f, 1.35f, 0.9f);
    [FormerlySerializedAs("sparkColor"), SerializeField] private Color _sparkColor = new Color(1.5f, 0.62f, 0.16f, 1f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int DurationId = Shader.PropertyToID("_Duration");
    static readonly int SizeId = Shader.PropertyToID("_Size");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    static readonly int SeedId = Shader.PropertyToID("_Seed");
    readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
    MaterialPropertyBlock propertyBlock;
    PlaybackStage stage;
    float elapsed;
    bool chainCompletion;
    bool missingShaderLogged;
    bool isPlaying;
    int cycleIndex;
    float activeChargeDuration;
    float activeCompletionDuration;

    public bool IsPlaying => isPlaying;

    void Awake() => EnsureCreated();

    void OnDisable()
    {
        isPlaying = false;
        foreach (MeshRenderer renderer in renderers)
        {
            if (renderer != null)
                renderer.enabled = false;
        }
    }

    void Update()
    {
        if (!Application.isPlaying || !isPlaying)
            return;

        CancelParentScale();
        float duration = stage == PlaybackStage.Charge ? activeChargeDuration : activeCompletionDuration;
        elapsed = Mathf.Min(elapsed + Time.deltaTime, Mathf.Max(0.05f, duration));
        float progress = elapsed / Mathf.Max(0.05f, duration);
        if (stage == PlaybackStage.Charge)
            ApplyChargeFrame(progress);
        else
            ApplyCompletionFrame(progress);

        if (elapsed < duration)
            return;

        if (stage == PlaybackStage.Charge && chainCompletion)
        {
            BeginCompletion();
            return;
        }

        isPlaying = false;
        gameObject.SetActive(false);
    }

    public void Play() => Play(_chargeDuration, _completionDuration);

    public void Play(float requestedChargeDuration) => Play(requestedChargeDuration, _completionDuration);

    public void Play(float requestedChargeDuration, float requestedCompletionDuration)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        EnsureCreated();
        if (!HasCreatedLayers())
            return;
        activeChargeDuration = SanitizeDuration(requestedChargeDuration);
        activeCompletionDuration = SanitizeDuration(requestedCompletionDuration);
        BeginCharge(true);
    }

    public void PlayCharge() => PlayCharge(_chargeDuration);

    public void PlayCharge(float requestedChargeDuration)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        EnsureCreated();
        if (!HasCreatedLayers())
            return;
        activeChargeDuration = SanitizeDuration(requestedChargeDuration);
        BeginCharge(false);
    }

    public void PlayCompletion() => PlayCompletion(_completionDuration);

    public void PlayCompletion(float requestedCompletionDuration)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        EnsureCreated();
        if (!HasCreatedLayers())
            return;
        activeCompletionDuration = SanitizeDuration(requestedCompletionDuration);
        BeginCompletion();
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
        if (!Application.isPlaying)
        {
            EnsureCreated();
            ApplyChargeFrame(progress);
        }
    }

    internal void ApplyCompletionEditorPreview(float progress)
    {
        if (!Application.isPlaying)
        {
            EnsureCreated();
            ApplyCompletionFrame(progress);
        }
    }

    internal void ClearGeneratedLayers()
    {
        for (int i = renderers.Count - 1; i >= 0; i--)
            DestroyLayer(renderers[i]);
        renderers.Clear();
    }

    void BeginCharge(bool completeAfterCharge)
    {
        CancelParentScale();
        elapsed = 0f;
        chainCompletion = completeAfterCharge;
        stage = PlaybackStage.Charge;
        isPlaying = true;
        cycleIndex = (cycleIndex + 1) % 1024;
        ApplyChargeFrame(0f);
    }

    void BeginCompletion()
    {
        CancelParentScale();
        elapsed = 0f;
        chainCompletion = false;
        stage = PlaybackStage.Completion;
        isPlaying = true;
        ApplyCompletionFrame(0f);
    }

    // 剣モデルの grip などは軸ごとに極端に違うスケール（例: 縦が横の約100倍）を持つ。
    // そのまま継ぐと球状の粒子が刃方向へ潰れて縦長になるため、実行中は親のスケールを打ち消して
    // ワールドで等倍（_size がそのまま半径 m）にする。エディタ上ではシーンやPrefabを書き換えない。
    void CancelParentScale()
    {
        if (!Application.isPlaying || transform.parent == null)
            return;

        Vector3 parentScale = transform.parent.lossyScale;
        transform.localScale = new Vector3(
            InverseScale(parentScale.x),
            InverseScale(parentScale.y),
            InverseScale(parentScale.z));
    }

    static float InverseScale(float scale) => Mathf.Abs(scale) > 1e-6f ? 1f / scale : 1f;

    static float SanitizeDuration(float duration) => Mathf.Max(0.05f, duration);

    void ApplyChargeFrame(float progress)
    {
        if (!HasCreatedLayers())
            return;

        float duration = Application.isPlaying ? activeChargeDuration : _chargeDuration;
        SetLayer(renderers[0], _particleColor, progress, duration, 0f, 1f);
        SetLayer(renderers[1], _chargeRayColor, progress, duration, 1f, 1f);
        SetLayer(renderers[2], _sparkColor, 0f, duration, 2f, 0f);
    }

    void ApplyCompletionFrame(float progress)
    {
        if (!HasCreatedLayers())
            return;

        float duration = Application.isPlaying ? activeCompletionDuration : _completionDuration;
        SetLayer(renderers[0], _particleColor, 1f, duration, 0f, 0f);
        SetLayer(renderers[1], _chargeRayColor, 1f, duration, 1f, 0f);
        SetLayer(renderers[2], _sparkColor, progress, duration, 2f, 1f);
    }

    void SetLayer(MeshRenderer target, Color color, float progress, float duration, float layer, float visibility)
    {
        target.enabled = visibility > 0f;
        propertyBlock.SetColor(BaseColorId, color);
        propertyBlock.SetFloat(ProgressId, progress);
        propertyBlock.SetFloat(DurationId, SanitizeDuration(duration));
        propertyBlock.SetFloat(SizeId, _size);
        propertyBlock.SetFloat(LayerId, layer);
        propertyBlock.SetFloat(SeedId, cycleIndex * 0.618034f);
        propertyBlock.SetFloat("_Visibility", visibility);
        target.SetPropertyBlock(propertyBlock);
    }

    void EnsureCreated()
    {
        if (!gameObject.scene.IsValid())
            return;
#if UNITY_EDITOR
        if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this))
            return;
#endif
        if (HasCreatedLayers())
            return;
        if (_shader == null)
        {
            if (!missingShaderLogged)
                Debug.LogError("SwordChargeEffect: Shader reference is missing.", this);
            missingShaderLogged = true;
            return;
        }

        ClearGeneratedLayers();
        propertyBlock = new MaterialPropertyBlock();
        renderers.Add(CreateLayer("ChargeParticles", CreateElementMesh("ChargeParticles", ChargeParticleCount), 0));
        renderers.Add(CreateLayer("ChargeRays", CreateElementMesh("ChargeRays", ChargeRayCount), 1));
        renderers.Add(CreateLayer("CompletionSparks", CreateElementMesh("CompletionSparks", CompletionSparkCount), 2));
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

        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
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

    // Each element is one quad. Its shape and motion come from the shader, so the mesh only stores
    // the quad corner in uv0 and four fixed per-element randoms in uv1.
    static Mesh CreateElementMesh(string meshName, int count)
    {
        var vertices = new Vector3[count * 4];
        var uv = new Vector2[vertices.Length];
        var random = new List<Vector4>(vertices.Length);
        var triangles = new int[count * 6];
        for (int i = 0; i < count; i++)
        {
            var values = new Vector4(
                Fraction(i * 0.618034f + 0.137f),
                Fraction(Mathf.Sin(i * 12.9898f + 1.3f) * 43758.547f),
                Fraction(Mathf.Sin(i * 78.233f + 4.1f) * 24634.635f),
                Fraction(i * 0.414214f + 0.271f));
            int vertex = i * 4;
            uv[vertex] = new Vector2(0f, 0f);
            uv[vertex + 1] = new Vector2(0f, 1f);
            uv[vertex + 2] = new Vector2(1f, 1f);
            uv[vertex + 3] = new Vector2(1f, 0f);
            for (int j = 0; j < 4; j++)
                random.Add(values);
            int triangle = i * 6;
            triangles[triangle] = vertex;
            triangles[triangle + 1] = vertex + 1;
            triangles[triangle + 2] = vertex + 2;
            triangles[triangle + 3] = vertex;
            triangles[triangle + 4] = vertex + 2;
            triangles[triangle + 5] = vertex + 3;
        }

        var mesh = new Mesh
        {
            name = meshName,
            vertices = vertices,
            uv = uv,
            triangles = triangles
        };
        mesh.SetUVs(1, random);
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(4f, 4f, 4f));
        mesh.UploadMeshData(true);
        return mesh;
    }

    static float Fraction(float value) => value - Mathf.Floor(value);
}
