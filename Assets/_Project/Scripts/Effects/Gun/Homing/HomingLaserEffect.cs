using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// E-11 ホーミングレーザーの軌跡エフェクト。
/// 先端は自分の transform 位置（または Play(Transform) で渡した追従先）で、通った跡を細い光の帯として残す。
/// Release() 後は尾が先端へ縮みながら消え、終わったら自分を非表示にする。見た目のみで判定は持たない。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class HomingLaserEffect : MonoBehaviour, IPlayableEffect
{
    const int SampleCount = 24;
    const int HistoryCapacity = 96;
    const float MinPointSpacing = 0.01f;

    [SerializeField] private Material _material;
    [Tooltip("追従を続ける最長時間。超えたら自動で Release する")]
    [SerializeField, Min(0.01f)] private float _duration = 3f;
    [Tooltip("帯の最大幅（m）")]
    [SerializeField, Min(0.001f)] private float _size = 0.035f;
    [Tooltip("尾の長さ（m）")]
    [SerializeField, Min(0.01f)] private float _length = 4f;
    [Tooltip("先端の光の半径（m）")]
    [SerializeField, Min(0f)] private float _headSize = 0.09f;
    [Tooltip("Release 後に尾が縮んで消えるまでの時間")]
    [SerializeField, Min(0.01f)] private float _fadeDuration = 0.2f;
    [SerializeField] private Color _glowColor = new Color(0.42f, 0.36f, 1f, 1f);
    [SerializeField] private Color _coreColor = new Color(1f, 1f, 1f, 1f);

    static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    static readonly int WidthId = Shader.PropertyToID("_Width");
    static readonly int HeadSizeId = Shader.PropertyToID("_HeadSize");
    static readonly int FadeId = Shader.PropertyToID("_Fade");

    // 古い順に並ぶワールド座標の履歴。末尾が先端。
    readonly List<Vector3> _history = new List<Vector3>(HistoryCapacity);
    readonly Vector3[] _samples = new Vector3[SampleCount];
    readonly Vector3[] _tangents = new Vector3[SampleCount];
    readonly List<Vector3> _vertices = new List<Vector3>(SampleCount * 2 + 4);
    readonly List<Vector3> _normals = new List<Vector3>(SampleCount * 2 + 4);
    readonly List<Vector4> _uvs = new List<Vector4>(SampleCount * 2 + 4);

    MeshFilter _meshFilter;
    MeshRenderer _meshRenderer;
    Mesh _mesh;
    MaterialPropertyBlock _propertyBlock;
    Transform _follow;
    Vector3 _headPosition;
    float _elapsed;
    float _fadeElapsed;
    bool _isPlaying;
    bool _isReleasing;
    bool _loggedMissingReferenceError;

    public bool IsPlaying => _isPlaying;

    /// <summary>自分の transform を先端として再生する。呼び出し側が毎フレーム transform を動かす。</summary>
    public void Play()
    {
        Play(null);
    }

    /// <summary>follow の位置を先端として再生する。null なら自分の transform を先端にする。</summary>
    public void Play(Transform follow)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (!EnsureCreated())
        {
            ResetState();
            gameObject.SetActive(false);
            return;
        }

        ResetState();
        _follow = follow;
        if (_follow != null)
            transform.position = _follow.position;
        _headPosition = transform.position;
        _history.Add(_headPosition);
        _isPlaying = true;
        _meshRenderer.enabled = true;
        RebuildMesh(1f);
    }

    /// <summary>先端の追従をやめ、尾を縮めながら消す。消え終わると自分を非表示にする。</summary>
    public void Release()
    {
        if (!_isPlaying || _isReleasing)
            return;

        if (_follow != null)
            _headPosition = _follow.position;
        else
            _headPosition = transform.position;
        AddPoint(_headPosition);

        _follow = null;
        _isReleasing = true;
        _fadeElapsed = 0f;
    }

    public void Stop()
    {
        ResetState();
        if (_meshRenderer != null)
            _meshRenderer.enabled = false;
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    void Awake()
    {
        _meshFilter = GetComponent<MeshFilter>();
        _meshRenderer = GetComponent<MeshRenderer>();
        if (!_isPlaying && _meshRenderer != null)
            _meshRenderer.enabled = false;
    }

    void OnDisable()
    {
        ResetState();
    }

    void OnDestroy()
    {
        if (_mesh == null)
            return;

        if (_meshFilter != null && _meshFilter.sharedMesh == _mesh)
            _meshFilter.sharedMesh = null;
        if (Application.isPlaying)
            Destroy(_mesh);
        else
            DestroyImmediate(_mesh);
        _mesh = null;
    }

    void LateUpdate()
    {
        if (!_isPlaying)
            return;

        float deltaTime = Time.deltaTime;
        float fade = 1f;

        if (!_isReleasing)
        {
            if (_follow != null)
            {
                if (!_follow.gameObject.activeInHierarchy)
                {
                    Release();
                }
                else
                {
                    transform.position = _follow.position;
                }
            }

            if (!_isReleasing)
            {
                _headPosition = transform.position;
                AddPoint(_headPosition);
                _elapsed += deltaTime;
                if (_elapsed >= _duration)
                    Release();
            }
        }

        if (_isReleasing)
        {
            _fadeElapsed += deltaTime;
            float t = _fadeElapsed / Mathf.Max(0.01f, _fadeDuration);
            if (t >= 1f)
            {
                Stop();
                return;
            }
            fade = 1f - t;
        }

        RebuildMesh(fade);
    }

    void ResetState()
    {
        _history.Clear();
        _follow = null;
        _elapsed = 0f;
        _fadeElapsed = 0f;
        _isPlaying = false;
        _isReleasing = false;
    }

    void AddPoint(Vector3 point)
    {
        if (!IsFinite(point))
            return;

        const float spacingSquared = MinPointSpacing * MinPointSpacing;
        int count = _history.Count;
        if (count == 1 && (point - _history[0]).sqrMagnitude < spacingSquared)
            return;
        if (count >= 2 && (point - _history[count - 2]).sqrMagnitude < spacingSquared)
        {
            // 先端は最新位置へ寄せ、点だけは増やさない。
            _history[count - 1] = point;
            return;
        }

        _history.Add(point);
        TrimHistory();
    }

    void TrimHistory()
    {
        // 先端から尾の長さを超えた古い点を捨てる（1点だけ余裕を残して補間に使う）。
        float accumulated = 0f;
        int keepFrom = 0;
        for (int i = _history.Count - 1; i > 0; i--)
        {
            accumulated += Vector3.Distance(_history[i], _history[i - 1]);
            if (accumulated > _length)
            {
                keepFrom = i - 1;
                break;
            }
        }

        int removeCount = Mathf.Max(keepFrom, _history.Count - HistoryCapacity);
        if (removeCount > 0)
            _history.RemoveRange(0, removeCount);
    }

    bool EnsureCreated()
    {
        if (_meshFilter == null)
            _meshFilter = GetComponent<MeshFilter>();
        if (_meshRenderer == null)
            _meshRenderer = GetComponent<MeshRenderer>();

        if (_material == null || _meshFilter == null || _meshRenderer == null)
        {
            if (!_loggedMissingReferenceError)
            {
                _loggedMissingReferenceError = true;
                Debug.LogError("[HomingLaserEffect] Material 参照が未設定のため生成しません。", this);
            }
            return false;
        }

        // Prefab アセット自体にはランタイムのメッシュを持たせない。
        // 呼び出し側が HideAndDontSave で生成した実行時インスタンスはシーン外でも再生する。
        bool isTransientRuntimeObject = gameObject.hideFlags == HideFlags.HideAndDontSave;
        if (!gameObject.scene.IsValid() && !isTransientRuntimeObject)
            return false;
#if UNITY_EDITOR
        if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this))
            return false;
#endif

        if (_propertyBlock == null)
            _propertyBlock = new MaterialPropertyBlock();

        if (_meshRenderer.sharedMaterial != _material)
            _meshRenderer.sharedMaterial = _material;
        _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _meshRenderer.receiveShadows = false;
        _meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        _meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        if (_mesh != null)
        {
            if (_meshFilter.sharedMesh != _mesh)
                _meshFilter.sharedMesh = _mesh;
            return true;
        }

        _mesh = new Mesh
        {
            name = "HomingLaserTrail (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        _mesh.MarkDynamic();
        _vertices.Clear();
        _normals.Clear();
        _uvs.Clear();
        for (int i = 0; i < SampleCount * 2 + 4; i++)
        {
            _vertices.Add(Vector3.zero);
            _normals.Add(Vector3.forward);
            _uvs.Add(Vector4.zero);
        }
        _mesh.SetVertices(_vertices);
        _mesh.SetNormals(_normals);
        _mesh.SetUVs(0, _uvs);
        _mesh.SetTriangles(BuildTriangles(), 0);
        _meshFilter.sharedMesh = _mesh;
        return true;
    }

    static int[] BuildTriangles()
    {
        var triangles = new int[(SampleCount - 1) * 6 + 6];
        int t = 0;
        for (int i = 0; i < SampleCount - 1; i++)
        {
            int v = i * 2;
            triangles[t++] = v;
            triangles[t++] = v + 1;
            triangles[t++] = v + 3;
            triangles[t++] = v;
            triangles[t++] = v + 3;
            triangles[t++] = v + 2;
        }

        int head = SampleCount * 2;
        triangles[t++] = head;
        triangles[t++] = head + 1;
        triangles[t++] = head + 2;
        triangles[t++] = head;
        triangles[t++] = head + 2;
        triangles[t] = head + 3;
        return triangles;
    }

    void RebuildMesh(float fade)
    {
        if (_mesh == null || _history.Count == 0)
            return;

        float visibleLength = _length * (_isReleasing ? Mathf.Clamp01(fade) : 1f);
        float trailLength = ResampleTrail(visibleLength);

        Transform self = transform;
        Vector3 min = Vector3.positiveInfinity;
        Vector3 max = Vector3.negativeInfinity;
        for (int i = 0; i < SampleCount; i++)
        {
            float u = (float)i / (SampleCount - 1);
            Vector3 local = self.InverseTransformPoint(_samples[i]);
            Vector3 tangent = self.InverseTransformDirection(_tangents[i]);
            int v = i * 2;
            _vertices[v] = local;
            _vertices[v + 1] = local;
            _normals[v] = tangent;
            _normals[v + 1] = tangent;
            _uvs[v] = new Vector4(u, -1f, 0f, 0f);
            _uvs[v + 1] = new Vector4(u, 1f, 0f, 0f);
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }

        Vector3 headLocal = self.InverseTransformPoint(_samples[SampleCount - 1]);
        int h = SampleCount * 2;
        _vertices[h] = headLocal;
        _vertices[h + 1] = headLocal;
        _vertices[h + 2] = headLocal;
        _vertices[h + 3] = headLocal;
        _uvs[h] = new Vector4(-1f, -1f, 1f, 0f);
        _uvs[h + 1] = new Vector4(1f, -1f, 1f, 0f);
        _uvs[h + 2] = new Vector4(1f, 1f, 1f, 0f);
        _uvs[h + 3] = new Vector4(-1f, 1f, 1f, 0f);

        _mesh.SetVertices(_vertices);
        _mesh.SetNormals(_normals);
        _mesh.SetUVs(0, _uvs);

        // 幅と先端の光は Shader 側で広げるので、その分だけ境界を膨らませてカリングを防ぐ。
        float scale = Mathf.Max(0.0001f, MinAbsScale(self.lossyScale));
        float pad = (Mathf.Max(_size, _headSize) + 0.05f) / scale;
        Bounds bounds = new Bounds((min + max) * 0.5f, max - min);
        bounds.Expand(pad * 2f);
        _mesh.bounds = bounds;

        // 長さがほぼ無い間は帯を描かず、先端だけ見せる。
        float ribbonFade = trailLength > 0.0001f ? 1f : 0f;
        _propertyBlock.SetColor(GlowColorId, _glowColor);
        _propertyBlock.SetColor(CoreColorId, _coreColor);
        _propertyBlock.SetFloat(WidthId, _size * ribbonFade);
        _propertyBlock.SetFloat(HeadSizeId, _headSize * Mathf.Lerp(0.6f, 1f, fade));
        _propertyBlock.SetFloat(FadeId, Mathf.Clamp01(fade));
        _meshRenderer.SetPropertyBlock(_propertyBlock);
    }

    /// <summary>履歴を先端から visibleLength ぶん等間隔に取り直す。戻り値は実際の帯の長さ。</summary>
    float ResampleTrail(float visibleLength)
    {
        int last = _history.Count - 1;
        float available = 0f;
        for (int i = last; i > 0; i--)
            available += Vector3.Distance(_history[i], _history[i - 1]);
        float trailLength = Mathf.Min(available, Mathf.Max(0f, visibleLength));

        Vector3 fallbackTangent = transform.forward;
        if (last > 0)
        {
            Vector3 d = _history[last] - _history[last - 1];
            if (d.sqrMagnitude > 1e-10f)
                fallbackTangent = d.normalized;
        }

        int segment = last;
        float segmentStartDistance = 0f;
        for (int s = SampleCount - 1; s >= 0; s--)
        {
            float distanceFromHead = trailLength * (1f - (float)s / (SampleCount - 1));
            while (segment > 0)
            {
                float segmentLength = Vector3.Distance(_history[segment], _history[segment - 1]);
                if (segmentStartDistance + segmentLength >= distanceFromHead || segment == 1)
                    break;
                segmentStartDistance += segmentLength;
                segment--;
            }

            if (segment == 0)
            {
                _samples[s] = _history[0];
                _tangents[s] = fallbackTangent;
                continue;
            }

            Vector3 a = _history[segment];
            Vector3 b = _history[segment - 1];
            float length = Vector3.Distance(a, b);
            float t = length > 1e-6f ? Mathf.Clamp01((distanceFromHead - segmentStartDistance) / length) : 0f;
            _samples[s] = Vector3.Lerp(a, b, t);
            Vector3 tangent = a - b;
            _tangents[s] = tangent.sqrMagnitude > 1e-10f ? tangent.normalized : fallbackTangent;
        }

        return trailLength;
    }

    static float MinAbsScale(Vector3 scale)
    {
        return Mathf.Min(Mathf.Abs(scale.x), Mathf.Min(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
    }

    static bool IsFinite(Vector3 v)
    {
        return !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
            || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
