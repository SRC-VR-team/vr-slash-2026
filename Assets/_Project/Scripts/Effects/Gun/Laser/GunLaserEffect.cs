using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>E-7 レーザーエフェクト。</summary>
[DisallowMultipleComponent]
public sealed class GunLaserEffect : MonoBehaviour, IPlayableEffect, ILaserShotEffect
{
    const int LayerCount = 4;
    const float MaximumLength = 20f;
    const float SustainedProgress = 0.32f;
    const float StopDuration = 0.12f;
    const string GeneratedRootName = "Gun Laser Runtime (Generated)";

    [SerializeField, FormerlySerializedAs("effectShader")] private Shader _shader;
    [SerializeField, Min(0.01f), FormerlySerializedAs("duration")] private float _duration = 0.32f;
    [SerializeField, Range(0.05f, MaximumLength), FormerlySerializedAs("length")] private float _length = MaximumLength;
    [SerializeField, Min(0.001f), FormerlySerializedAs("coreRadius")] private float _coreRadius = 0.018f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("glowRadius")] private float _glowRadius = 0.075f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("accentRadius")] private float _accentRadius = 0.11f;
    [SerializeField, FormerlySerializedAs("showMuzzleAccent")] private bool _showMuzzleAccent = true;
    [SerializeField, FormerlySerializedAs("showEndpointAccent")] private bool _showEndpointAccent = true;
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("glowColor")] private Color _glowColor = new Color(0.18f, 0.85f, 2.8f, 0.34f);
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("coreColor")] private Color _coreColor = new Color(2.8f, 3.5f, 4f, 0.96f);
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("accentColor")] private Color _accentColor = new Color(1.2f, 2.5f, 4f, 0.72f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    static readonly int SeedId = Shader.PropertyToID("_Seed");

    readonly List<MeshRenderer> renderers = new List<MeshRenderer>(LayerCount);
    readonly List<Mesh> meshes = new List<Mesh>(2);
    Transform generatedRoot;
    Vector3 initialScale;
    Quaternion stopRotation;
    Material runtimeMaterial;
    MaterialPropertyBlock propertyBlock;
    float elapsed;
    float playLength;
    int playIndex;
    bool isPlaying;
    bool isSustained;
    bool stopping;
    float stopElapsed;
    bool loggedMissingReferenceError;

    public bool IsPlaying => isPlaying;

    void Awake()
    {
        initialScale = transform.localScale;
        playLength = _length;
        EnsureCreated();
        SetVisible(false);
    }

    void OnEnable()
    {
        playLength = _length;
        EnsureCreated();
        if (!isPlaying)
            SetVisible(false);
    }

    void Update()
    {
        if (!isPlaying)
            return;

        if (stopping)
        {
            float stopDuration = StopDuration;
            stopElapsed = Mathf.Min(
                stopElapsed + Mathf.Max(0f, Time.deltaTime),
                stopDuration
            );
            float stopProgress = stopElapsed / stopDuration;
            float collapse = 1f - Mathf.SmoothStep(0f, 1f, stopProgress);
            ApplyFrame(SustainedProgress, collapse, collapse, collapse);
            if (stopElapsed < stopDuration)
                return;

            isPlaying = false;
            isSustained = false;
            stopping = false;
            stopElapsed = 0f;
            elapsed = 0f;
            SetVisible(false);
            return;
        }

        if (isSustained)
            return;

        float playDuration = Mathf.Max(0.01f, _duration);
        elapsed = Mathf.Min(elapsed + Mathf.Max(0f, Time.deltaTime), playDuration);
        ApplyFrame(elapsed / playDuration);
        if (elapsed < playDuration)
            return;

        isPlaying = false;
        isSustained = false;
        elapsed = 0f;
        SetVisible(false);
    }

    public void Play()
    {
        PlayInternal(_length, false);
    }

    public void Play(Vector3 origin, Vector3 direction, float beamLength)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector3.forward;
        direction.Normalize();
        PlayInternal(beamLength, true);
        SetWorldPose(origin, Quaternion.LookRotation(direction));
    }

    public void Refresh(Vector3 origin, Vector3 direction, float beamLength)
    {
        if (!isActiveAndEnabled)
            return;

        SetWorldPose(origin, Quaternion.LookRotation(direction));
        playLength = Mathf.Clamp(beamLength, 0.05f, MaximumLength);

        stopping = false;
        stopElapsed = 0f;
        if (!isSustained)
        {
            isSustained = true;
            isPlaying = true;
            SetVisible(true);
        }

        ApplyFrame(SustainedProgress);
    }

    void SetWorldPose(Vector3 origin, Quaternion rotation)
    {
        Transform parent = transform.parent;
        transform.position = origin;
        transform.localRotation = parent != null ? Quaternion.identity : rotation;
        // shortcut: lossyScale はシアーを表せない。祖先で非一様スケールと回転を重ねる場合は行列補正が必要。
        Vector3 scale = parent != null ? parent.lossyScale : Vector3.one;
        transform.localScale = new Vector3(
            InverseScale(scale.x),
            InverseScale(scale.y),
            InverseScale(scale.z));

        if (generatedRoot != null)
        {
            // 相殺する軸がずれないよう、親の拡大率を打ち消してから描画ルートを回転する。
            generatedRoot.rotation = rotation;
            generatedRoot.localScale = initialScale;
        }
    }

    static float InverseScale(float value)
    {
        return Mathf.Abs(value) > 0.000001f ? 1f / value : 1f;
    }

    void PlayInternal(float requestedLength, bool sustained)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
        if (!isActiveAndEnabled)
        {
            isPlaying = false;
            isSustained = false;
            stopping = false;
            stopElapsed = 0f;
            return;
        }

        EnsureCreated();
        if (renderers.Count != LayerCount)
        {
            isPlaying = false;
            isSustained = false;
            stopping = false;
            stopElapsed = 0f;
            return;
        }

        playLength = Mathf.Clamp(requestedLength, 0.05f, MaximumLength);
        elapsed = 0f;
        stopElapsed = 0f;
        playIndex = (playIndex + 1) % 1024;
        stopping = false;
        isSustained = sustained;
        isPlaying = true;
        SetVisible(true);
        ApplyFrame(sustained ? SustainedProgress : 0f);
    }

    public void Stop()
    {
        if (stopping)
            return;

        if (!isPlaying || !isSustained)
        {
            isPlaying = false;
            isSustained = false;
            stopping = false;
            stopElapsed = 0f;
            elapsed = 0f;
            SetVisible(false);
            return;
        }

        stopping = true;
        stopRotation = generatedRoot.rotation;
        stopElapsed = 0f;
        isSustained = false;
        elapsed = 0f;
        ApplyFrame(SustainedProgress, 1f, 1f, 1f);
    }

    /// <summary>
    /// 停止の収束中だけ、ビームの起点を渡した位置へ合わせる。向きと長さは停止時のまま。
    /// 船が進んでも残光の根元だけ取り残されないようにする（#260）。
    /// </summary>
    public void FollowStopping(Vector3 origin)
    {
        if (!isPlaying || !stopping)
            return;

        SetWorldPose(origin, stopRotation);
    }

    void StopImmediately()
    {
        isPlaying = false;
        isSustained = false;
        stopping = false;
        stopElapsed = 0f;
        elapsed = 0f;
        SetVisible(false);
    }

    internal void ApplyEditorPreview(float progress)
    {
        if (Application.isPlaying)
            return;

        EnsureCreated();
        isPlaying = false;
        isSustained = false;
        stopping = false;
        stopElapsed = 0f;
        playLength = Mathf.Clamp(_length, 0.05f, MaximumLength);
        SetVisible(true);
        ApplyFrame(Mathf.Clamp01(progress));
    }

    internal void ClearGeneratedLayers()
    {
        isPlaying = false;
        isSustained = false;
        stopping = false;
        stopElapsed = 0f;
        elapsed = 0f;
        ClearGeneratedContent();
    }

    void OnDisable()
    {
        StopImmediately();
    }

    void OnDestroy() => ClearGeneratedContent();

    void OnValidate()
    {
        _duration = Mathf.Max(0.01f, _duration);
        _length = Mathf.Clamp(_length, 0.05f, MaximumLength);
        _coreRadius = Mathf.Max(0.001f, _coreRadius);
        _glowRadius = Mathf.Max(_coreRadius, _glowRadius);
        _accentRadius = Mathf.Max(0.001f, _accentRadius);
    }

    void ApplyFrame(
        float progress,
        float opacityScale = 1f,
        float lengthScale = 1f,
        float radiusScale = 1f)
    {
        if (renderers.Count != LayerCount)
            return;

        progress = Mathf.Clamp01(progress);
        float onset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.16f, progress));
        float decay = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 1f, progress));
        float pulse = 1f + Mathf.Sin(progress * 31f + playIndex * 1.7f) * 0.035f * decay;
        float visibleLength = Mathf.Clamp(playLength, 0.05f, MaximumLength) * onset * lengthScale;

        SetBeamTransform(renderers[0].transform, _glowRadius * pulse * radiusScale, visibleLength);
        SetBeamTransform(renderers[1].transform, _coreRadius * pulse * radiusScale, visibleLength);

        float muzzleScale = _accentRadius * onset * decay * radiusScale;
        renderers[2].transform.localPosition = Vector3.zero;
        renderers[2].transform.localScale = Vector3.one * muzzleScale;
        renderers[2].enabled = _showMuzzleAccent && muzzleScale > 0.0001f;

        float endpointScale = _accentRadius * 0.72f * onset * decay * radiusScale;
        renderers[3].transform.localPosition = Vector3.forward * visibleLength;
        renderers[3].transform.localScale = Vector3.one * endpointScale;
        renderers[3].enabled = _showEndpointAccent && endpointScale > 0.0001f;

        float opacity = decay * opacityScale;
        SetLayerProperties(renderers[0], _glowColor, 0, progress, opacity);
        SetLayerProperties(renderers[1], _coreColor, 1, progress, opacity);
        SetLayerProperties(renderers[2], _accentColor, 2, progress, opacity);
        SetLayerProperties(renderers[3], _coreColor, 3, progress, opacity);
    }

    static void SetBeamTransform(Transform target, float radius, float beamLength)
    {
        target.localPosition = Vector3.zero;
        target.localRotation = Quaternion.identity;
        target.localScale = new Vector3(radius, radius, beamLength);
    }

    void SetLayerProperties(MeshRenderer target, Color color, int layer, float progress, float opacity)
    {
        propertyBlock ??= new MaterialPropertyBlock();
        color.a *= opacity;
        propertyBlock.SetColor(BaseColorId, color);
        propertyBlock.SetFloat(ProgressId, progress);
        propertyBlock.SetFloat(LayerId, layer);
        propertyBlock.SetFloat(SeedId, playIndex * 0.618034f);
        target.SetPropertyBlock(propertyBlock);
    }

    void EnsureCreated()
    {
        bool isTransientRuntimeObject = gameObject.hideFlags == HideFlags.HideAndDontSave;
        if (HasCreatedLayers() || (!gameObject.scene.IsValid() && !isTransientRuntimeObject))
            return;
#if UNITY_EDITOR
        if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this))
            return;
#endif

        if (_shader == null)
        {
            if (!loggedMissingReferenceError)
            {
                loggedMissingReferenceError = true;
                Debug.LogError("[GunLaserEffect] Shader 参照が未設定のため生成しません。", this);
            }
            return;
        }

        ClearGeneratedContent();
        RemoveStaleGeneratedRoot();

        generatedRoot = new GameObject(GeneratedRootName)
        {
            hideFlags = HideFlags.HideAndDontSave
        }.transform;
        generatedRoot.SetParent(transform, false);
        generatedRoot.gameObject.layer = gameObject.layer;

        runtimeMaterial = new Material(_shader)
        {
            name = "E7 Laser Material (Runtime)",
            hideFlags = HideFlags.HideAndDontSave,
            enableInstancing = true
        };
        propertyBlock = new MaterialPropertyBlock();

        Mesh beamMesh = CreateBeamMesh();
        Mesh accentMesh = CreateAccentMesh();
        meshes.Add(beamMesh);
        meshes.Add(accentMesh);
        renderers.Add(CreateLayer("OuterGlow", beamMesh, 0));
        renderers.Add(CreateLayer("BrightCore", beamMesh, 1));
        renderers.Add(CreateLayer("MuzzleAccent", accentMesh, 2));
        renderers.Add(CreateLayer("EndpointAccent", accentMesh, 3));
        SetVisible(false);
    }

    bool HasCreatedLayers()
    {
        if (generatedRoot == null || runtimeMaterial == null || renderers.Count != LayerCount)
            return false;

        for (int i = 0; i < renderers.Count; i++)
            if (renderers[i] == null)
                return false;
        return true;
    }

    MeshRenderer CreateLayer(string layerName, Mesh mesh, int sortingOrder)
    {
        var layer = new GameObject(layerName) { hideFlags = HideFlags.HideAndDontSave };
        layer.transform.SetParent(generatedRoot, false);
        layer.layer = gameObject.layer;
        var filter = layer.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        var renderer = layer.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = runtimeMaterial;
        renderer.sortingOrder = sortingOrder;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return renderer;
    }

    void SetVisible(bool visible)
    {
        for (int i = 0; i < renderers.Count; i++)
            if (renderers[i] != null)
                renderers[i].enabled = visible;
    }

    void RemoveStaleGeneratedRoot()
    {
        Transform staleRoot = transform.Find(GeneratedRootName);
        if (staleRoot == null || staleRoot.hideFlags != HideFlags.HideAndDontSave)
            return;

        staleRoot.gameObject.SetActive(false);
        var staleAssets = new HashSet<Object>();
        var staleFilters = staleRoot.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < staleFilters.Length; i++)
            staleAssets.Add(staleFilters[i].sharedMesh);
        var staleRenderers = staleRoot.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < staleRenderers.Length; i++)
            staleAssets.Add(staleRenderers[i].sharedMaterial);
        foreach (Object staleAsset in staleAssets)
            DestroyRuntimeObject(staleAsset);
        DestroyRuntimeObject(staleRoot.gameObject);
    }

    void ClearGeneratedContent()
    {
        renderers.Clear();

        if (generatedRoot != null)
        {
            generatedRoot.gameObject.SetActive(false);
            generatedRoot.name = GeneratedRootName + " (Destroying)";
            DestroyRuntimeObject(generatedRoot.gameObject);
            generatedRoot = null;
        }

        for (int i = 0; i < meshes.Count; i++)
            DestroyRuntimeObject(meshes[i]);
        meshes.Clear();

        DestroyRuntimeObject(runtimeMaterial);
        runtimeMaterial = null;
        propertyBlock = null;
    }

    static void DestroyRuntimeObject(Object target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    static Mesh CreateBeamMesh()
    {
        const int planeCount = 3;
        var vertices = new List<Vector3>(planeCount * 4);
        var uv = new List<Vector2>(planeCount * 4);
        var triangles = new List<int>(planeCount * 6);

        for (int i = 0; i < planeCount; i++)
        {
            float angle = i * Mathf.PI / planeCount;
            Vector3 side = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            AddBeamQuad(vertices, uv, triangles, side);
        }

        var mesh = new Mesh { name = "E7 Laser Beam" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(2.2f, 2.2f, 1.02f));
        mesh.UploadMeshData(true);
        mesh.hideFlags = HideFlags.HideAndDontSave;
        return mesh;
    }

    static void AddBeamQuad(List<Vector3> vertices, List<Vector2> uv, List<int> triangles, Vector3 side)
    {
        int first = vertices.Count;
        vertices.Add(-side);
        vertices.Add(side);
        vertices.Add(side + Vector3.forward);
        vertices.Add(-side + Vector3.forward);
        uv.Add(new Vector2(0f, 0f));
        uv.Add(new Vector2(0f, 1f));
        uv.Add(new Vector2(1f, 1f));
        uv.Add(new Vector2(1f, 0f));
        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }

    static Mesh CreateAccentMesh()
    {
        const int planeCount = 3;
        var vertices = new List<Vector3>(planeCount * 4);
        var uv = new List<Vector2>(planeCount * 4);
        var triangles = new List<int>(planeCount * 6);

        AddAccentQuad(vertices, uv, triangles, Vector3.right, Vector3.up);
        AddAccentQuad(vertices, uv, triangles, Vector3.right, Vector3.forward);
        AddAccentQuad(vertices, uv, triangles, Vector3.up, Vector3.forward);

        var mesh = new Mesh { name = "E7 Laser Accent" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.02f);
        mesh.UploadMeshData(true);
        mesh.hideFlags = HideFlags.HideAndDontSave;
        return mesh;
    }

    static void AddAccentQuad(
        List<Vector3> vertices,
        List<Vector2> uv,
        List<int> triangles,
        Vector3 axisA,
        Vector3 axisB)
    {
        int first = vertices.Count;
        vertices.Add(-axisA - axisB);
        vertices.Add(-axisA + axisB);
        vertices.Add(axisA + axisB);
        vertices.Add(axisA - axisB);
        uv.Add(new Vector2(0f, 0f));
        uv.Add(new Vector2(0f, 1f));
        uv.Add(new Vector2(1f, 1f));
        uv.Add(new Vector2(1f, 0f));
        triangles.Add(first);
        triangles.Add(first + 1);
        triangles.Add(first + 2);
        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 3);
    }
}
