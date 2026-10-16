using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

/// <summary>
/// E-3 ため斬撃エフェクト。飛んでいく弾（projectile）を追いかけ、一定距離ごとに三日月の斬撃をその場へ置いていく。
/// 置いた斬撃は傾きの違う三日月を重ねた渦として開き、外向きの火花を散らしながらその場で燃え尽きる。
/// エフェクト自身は動かない。移動と当たり判定は弾側が持ち、ここは見た目だけを担当する。
///
/// 軸は E-1/E-2 と同じ：ローカル XY が振りの面、+Y が弧の頂点（標的・飛ぶ方向）、+Z が振りの面の法線。
/// 呼び出し側は発射位置と向きを transform に、刃の長さに合わせた大きさを localScale に設定し、
/// 船側（SwordSwingDetector.MotionReference）の子に付けて使い回す。
/// </summary>
[DisallowMultipleComponent]
public sealed class ChargeSlashEffect : MonoBehaviour, IPlayableEffect
{
    /// <summary>同時に置いておける斬撃の数。古いものから使い回す。</summary>
    public const int MaxSlashes = 8;
    /// <summary>弾が消えたことを通知されなくても、斬撃を置き続ける上限秒数。</summary>
    const float MaxEmitSeconds = 3f;
    /// <summary>エディタプレビューで想定する弾の速さ（ローカル単位/秒）と斬撃数。</summary>
    const float PreviewSpeed = 12f;
    const int PreviewDrops = 5;
    const int SparksPerSlash = 18;
    const int ArcSegments = 48;
    const int ArcRings = 6;
    /// <summary>火花と外側の三日月を含めた、斬撃半径に対する最大到達距離。</summary>
    const float ReachRatio = 2.2f;

    [SerializeField, FormerlySerializedAs("slashShader")] private Shader _shader;
    [Tooltip("置いた斬撃1つが開いて消えるまでの秒数")]
    [SerializeField, Min(0.05f)] private float _duration = 0.32f;
    [SerializeField, Min(0.01f)] private float _size = 0.9f;
    [Tooltip("弾がローカル単位でどれだけ進むごとに斬撃を置くか（_size 倍される）")]
    [SerializeField, Min(0.1f)] private float _spacing = 0.9f;
    [SerializeField, Range(30f, 300f)] private float _arcDegrees = 190f;
    [SerializeField] private Color _glowColor = new Color(1f, 0.16f, 0.02f, 0.55f);
    [SerializeField] private Color _slashColor = new Color(1f, 0.4f, 0.03f, 1f);
    [SerializeField] private Color _coreColor = new Color(1f, 0.95f, 0.7f, 1f);
    [SerializeField] private Color _sparkColor = new Color(1f, 0.72f, 0.25f, 1f);

    static readonly int NowId = Shader.PropertyToID("_Now");
    static readonly int LifeId = Shader.PropertyToID("_Life");
    static readonly int SizeId = Shader.PropertyToID("_Size");
    static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    static readonly int SlashColorId = Shader.PropertyToID("_SlashColor");
    static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    static readonly int SparkColorId = Shader.PropertyToID("_SparkColor");
    static readonly int[] SlotIds = CreateSlotIds();

    /// <summary>斬撃ごとの置いた位置（xyz, ローカル）と置いた時刻（w）。未使用は w が負。</summary>
    readonly Vector4[] slots = new Vector4[MaxSlashes];
    MeshRenderer meshRenderer;
    Mesh mesh;
    Material material;
    float builtArcDegrees;
    int nextSlot;
    float now;
    Transform source;
    bool emitting;
    bool hasDropped;
    Vector3 lastDrop;
    bool isPlaying;
    bool loggedMissingReferenceError;

    public bool IsPlaying => isPlaying;

    /// <summary>弾を追いかけて斬撃を置き続けているか。</summary>
    public bool IsEmitting => emitting;

    /// <summary>置いた斬撃1つの表示秒数。</summary>
    public float Duration => _duration;

    /// <summary>いま表示中の斬撃の数。</summary>
    public int ActiveSlashCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < MaxSlashes; i++)
            {
                if (IsAlive(slots[i]))
                    count++;
            }
            return count;
        }
    }

    void Awake()
    {
        ClearSlots();
        EnsureCreated();
    }

    void OnEnable()
    {
        if (!Application.isPlaying)
            return;

        // Instantiate 直後や再有効化では、その場に斬撃を1つ出す（Play() と同じ）。
        EnsureCreated();
        Begin(null);
    }

    void OnDisable()
    {
        isPlaying = false;
        emitting = false;
        source = null;
        ClearSlots();
    }

    void Update()
    {
        if (Application.isPlaying && isPlaying)
            Tick(Time.deltaTime);
    }

    /// <summary>弾を持たずに、transform の位置へ斬撃を1つだけ出す。</summary>
    public void Play() => Play(null);

    /// <summary>
    /// 弾を追いかけて斬撃を置いていく。弾が非アクティブ・破棄されるか EndEmission() で置くのをやめ、
    /// 置いた斬撃が消え終わったら自分を非表示にする。
    /// </summary>
    public void Play(Transform projectile)
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        EnsureCreated();
        Begin(projectile);
    }

    /// <summary>弾が命中・消滅したときに呼ぶ。新しい斬撃は置かず、置いた分は最後まで再生する。</summary>
    public void EndEmission()
    {
        emitting = false;
        source = null;
    }

    public void Stop()
    {
        isPlaying = false;
        emitting = false;
        source = null;
        ClearSlots();
        if (gameObject.activeSelf)
            gameObject.SetActive(false);
    }

    /// <summary>
    /// エディタ用プレビュー。ローカル +Y へ一定の速さで飛ぶ弾を想定し、
    /// 進行度 0〜1 で最初の斬撃が出てから最後の斬撃が消えるまでを表示する。
    /// </summary>
    internal void ApplyEditorPreview(float progress)
    {
        if (Application.isPlaying)
            return;

        EnsureCreated();
        float spacing = SpacingLocal;
        float interval = spacing / PreviewSpeed;
        ClearSlots();
        now = Mathf.Clamp01(progress) * ((PreviewDrops - 1) * interval + _duration);
        for (int i = 0; i < PreviewDrops; i++)
        {
            float birth = i * interval;
            if (birth <= now)
                slots[i] = new Vector4(0f, i * spacing, 0f, birth);
        }
        ApplyFrame();
    }

    float SpacingLocal => Mathf.Max(0.1f, _spacing) * _size;

    void Tick(float deltaTime)
    {
        now += deltaTime;
        if (emitting)
        {
            if (source == null || !source.gameObject.activeInHierarchy || now > MaxEmitSeconds)
                EndEmission();
            else
                SampleSource();
        }

        ApplyFrame();
        if (!emitting && ActiveSlashCount == 0)
        {
            isPlaying = false;
            gameObject.SetActive(false);
        }
    }

    void Begin(Transform projectile)
    {
        ClearSlots();
        now = 0f;
        source = projectile;
        emitting = projectile != null;
        hasDropped = false;
        isPlaying = true;
        if (emitting)
            SampleSource();
        else
            Drop(Vector3.zero);
        ApplyFrame();
    }

    void SampleSource()
    {
        Vector3 position = transform.InverseTransformPoint(source.position);
        if (!hasDropped)
        {
            hasDropped = true;
            lastDrop = position;
            Drop(position);
            return;
        }

        // Like RateOverDistance: drop slashes at even intervals along the path the projectile travelled.
        float spacing = SpacingLocal;
        Vector3 delta = position - lastDrop;
        float distance = delta.magnitude;
        if (distance < spacing)
            return;

        Vector3 direction = delta / distance;
        for (int i = 0; i < MaxSlashes && distance >= spacing; i++)
        {
            lastDrop += direction * spacing;
            distance -= spacing;
            Drop(lastDrop);
        }
        // A jump longer than the ring buffer skips ahead instead of queueing stale slashes.
        if (distance >= spacing)
            lastDrop = position;
    }

    void Drop(Vector3 localPosition)
    {
        slots[nextSlot] = new Vector4(localPosition.x, localPosition.y, localPosition.z, now);
        nextSlot = (nextSlot + 1) % MaxSlashes;
    }

    void ClearSlots()
    {
        for (int i = 0; i < MaxSlashes; i++)
            slots[i] = new Vector4(0f, 0f, 0f, -1000f);
        nextSlot = 0;
    }

    bool IsAlive(Vector4 slot) => slot.w > -1f && now - slot.w < _duration;

    void ApplyFrame()
    {
        if (material == null)
            return;

        material.SetFloat(NowId, now);
        material.SetFloat(LifeId, _duration);
        material.SetFloat(SizeId, _size);
        material.SetColor(GlowColorId, _glowColor);
        material.SetColor(SlashColorId, _slashColor);
        material.SetColor(CoreColorId, _coreColor);
        material.SetColor(SparkColorId, _sparkColor);

        // Vertices are offset per slash in the shader, so the culling bounds cover every live slash.
        float reach = _size * ReachRatio;
        var bounds = new Bounds(Vector3.zero, Vector3.one * 0.01f);
        bool any = false;
        for (int i = 0; i < MaxSlashes; i++)
        {
            material.SetVector(SlotIds[i], slots[i]);
            if (!IsAlive(slots[i]))
                continue;

            var slashBounds = new Bounds((Vector3)slots[i], Vector3.one * reach * 2f);
            if (any) bounds.Encapsulate(slashBounds);
            else bounds = slashBounds;
            any = true;
        }
        meshRenderer.localBounds = bounds;
    }

    void EnsureCreated()
    {
        if (!gameObject.scene.IsValid())
            return;
        if (_shader == null)
        {
            if (!loggedMissingReferenceError)
            {
                loggedMissingReferenceError = true;
                Debug.LogError("[ChargeSlashEffect] Shader 参照が未設定のため生成しません。", this);
            }
            return;
        }

        if (meshRenderer == null)
        {
            var child = new GameObject("ChargeSlash") { hideFlags = HideFlags.HideAndDontSave };
            child.transform.SetParent(transform, false);
            child.layer = gameObject.layer;
            child.AddComponent<MeshFilter>();
            meshRenderer = child.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            material = new Material(_shader) { name = "ChargeSlash (Runtime)", hideFlags = HideFlags.HideAndDontSave };
            meshRenderer.sharedMaterial = material;
        }

        if (mesh != null && Mathf.Approximately(builtArcDegrees, _arcDegrees))
            return;

        DestroyObject(mesh);
        mesh = CreateMesh(_arcDegrees);
        builtArcDegrees = _arcDegrees;
        meshRenderer.GetComponent<MeshFilter>().sharedMesh = mesh;
        ApplyFrame();
    }

    void OnDestroy()
    {
        if (meshRenderer != null)
            DestroyObject(meshRenderer.gameObject);
        DestroyObject(mesh);
        DestroyObject(material);
    }

    static void DestroyObject(Object target)
    {
        if (target == null)
            return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }

    static int[] CreateSlotIds()
    {
        var ids = new int[MaxSlashes];
        for (int i = 0; i < MaxSlashes; i++)
            ids[i] = Shader.PropertyToID("_Slash" + i);
        return ids;
    }

    sealed class MeshBuilder
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector2> Uv = new List<Vector2>();
        public readonly List<Vector4> Slash = new List<Vector4>();
        public readonly List<Vector4> Spark = new List<Vector4>();
        public readonly List<int> Triangles = new List<int>();
    }

    /// <summary>斬撃の置き場所（スロット）ごとに、向きと形を少しずつ変えた斬撃を1つずつ持つメッシュを作る。</summary>
    static Mesh CreateMesh(float arcDegrees)
    {
        var builder = new MeshBuilder();
        for (int i = 0; i < MaxSlashes; i++)
        {
            float seed = Hash(i + 1.37f);
            float side = i % 2 == 0 ? -1f : 1f;
            // Alternate the swing direction and tilt like consecutive cuts.
            var rotation = Quaternion.Euler(0f, side * 6f, side * (10f + 14f * seed));
            float scale = 0.92f + 0.16f * Hash(seed * 5.3f);
            bool reversed = i % 2 == 1;
            // Main crescent with glow, then two thinner crescents at other tilts that open slightly later and swirl around it.
            AddCrescent(builder, i, seed, rotation, scale, reversed, arcDegrees, 0f, true);
            var inner = rotation * Quaternion.Euler(12f, 0f, side * 38f);
            AddCrescent(builder, i, seed + 0.31f, inner, scale * 0.72f, reversed, arcDegrees * 0.85f, 0.06f, false);
            var outer = rotation * Quaternion.Euler(-10f, 0f, -side * 26f);
            AddCrescent(builder, i, seed + 0.67f, outer, scale * 1.18f, reversed, arcDegrees * 0.7f, 0.12f, false);
            AddSparks(builder, i, seed, rotation, scale, arcDegrees);
        }

        var result = new Mesh { name = "ChargeSlash", hideFlags = HideFlags.HideAndDontSave };
        result.indexFormat = builder.Vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        result.SetVertices(builder.Vertices);
        result.SetUVs(0, builder.Uv);
        result.SetUVs(1, builder.Slash);
        result.SetUVs(2, builder.Spark);
        result.SetTriangles(builder.Triangles, 0);
        result.RecalculateBounds();
        result.UploadMeshData(true);
        return result;
    }

    static void AddCrescent(MeshBuilder builder, int index, float seed, Quaternion rotation, float scale,
        bool reversed, float degrees, float delay, bool withGlow)
    {
        if (withGlow)
            AddRibbon(builder, index, 0f, seed, delay, rotation, scale, reversed, degrees, 0.93f, 0.34f);
        AddRibbon(builder, index, 1f, seed, delay, rotation, scale, reversed, degrees * 0.96f, 0.84f, 0.42f);
        AddRibbon(builder, index, 2f, seed, delay, rotation, scale, reversed, degrees * 0.9f, 0.985f, 0.05f);
    }

    /// <summary>XY 平面上、+Y を頂点とする三日月の帯を追加する。</summary>
    static void AddRibbon(MeshBuilder builder, int index, float layer, float seed, float delay, Quaternion rotation,
        float scale, bool reversed, float degrees, float outerRadius, float width)
    {
        int start = builder.Vertices.Count;
        for (int i = 0; i <= ArcSegments; i++)
        {
            float t = i / (float)ArcSegments;
            float head = reversed ? 1f - t : t;
            float angle = Mathf.Lerp(-degrees * 0.5f, degrees * 0.5f, t) * Mathf.Deg2Rad;
            // Thick near the head of the swing and thin toward its tail.
            float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), 0.7f) * Mathf.Lerp(0.35f, 1.15f, head);
            var direction = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
            for (int j = 0; j < ArcRings; j++)
            {
                float v = j / (float)(ArcRings - 1);
                float radius = outerRadius - width * taper * (1f - v);
                builder.Vertices.Add(rotation * (direction * radius * scale));
                builder.Uv.Add(new Vector2(head, v));
                builder.Slash.Add(new Vector4(index, layer, seed, delay));
                builder.Spark.Add(Vector4.zero);
                if (i == ArcSegments || j == ArcRings - 1)
                    continue;
                int vertex = start + i * ArcRings + j;
                builder.Triangles.Add(vertex);
                builder.Triangles.Add(vertex + 1);
                builder.Triangles.Add(vertex + ArcRings + 1);
                builder.Triangles.Add(vertex);
                builder.Triangles.Add(vertex + ArcRings + 1);
                builder.Triangles.Add(vertex + ArcRings);
            }
        }
    }

    static void AddSparks(MeshBuilder builder, int index, float seed, Quaternion rotation, float scale, float degrees)
    {
        for (int i = 0; i < SparksPerSlash; i++)
        {
            float random = Hash(index * 17.1f + i * 3.7f + seed);
            float t = (i + 0.2f + 0.6f * random) / SparksPerSlash;
            float angle = Mathf.Lerp(-degrees * 0.45f, degrees * 0.45f, t) * Mathf.Deg2Rad;
            var radial = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
            var tangent = new Vector3(radial.y, -radial.x, 0f) * (index % 2 == 0 ? 1f : -1f);
            // Thin streaks shoot outward from the arc, stretched along their flight direction.
            float inward = Hash(random * 2.9f) < 0.25f ? -0.6f : 1f;
            Vector3 planar = (radial * inward + tangent * (0.15f + 0.3f * random)).normalized;
            Vector3 velocity = rotation * (planar * (0.35f + 0.55f * Hash(random * 9.1f)) * scale);
            Vector3 center = rotation * (radial * (0.88f + 0.12f * random) * scale);
            Vector3 along = rotation * planar;
            Vector3 across = rotation * new Vector3(-planar.y, planar.x, 0f);
            float length = 0.05f + 0.1f * Hash(random * 7.3f);
            float width = 0.004f + 0.003f * Hash(random * 4.3f);
            float delay = 0.04f + 0.3f * Hash(random * 5.7f);

            int vertex = builder.Vertices.Count;
            builder.Vertices.Add(center - along * length - across * width);
            builder.Vertices.Add(center - along * length + across * width);
            builder.Vertices.Add(center + along * length + across * width);
            builder.Vertices.Add(center + along * length - across * width);
            builder.Uv.Add(new Vector2(0f, 0f));
            builder.Uv.Add(new Vector2(0f, 1f));
            builder.Uv.Add(new Vector2(1f, 1f));
            builder.Uv.Add(new Vector2(1f, 0f));
            for (int j = 0; j < 4; j++)
            {
                builder.Slash.Add(new Vector4(index, 3f, seed, 0f));
                builder.Spark.Add(new Vector4(velocity.x, velocity.y, velocity.z, delay));
            }
            builder.Triangles.Add(vertex);
            builder.Triangles.Add(vertex + 1);
            builder.Triangles.Add(vertex + 2);
            builder.Triangles.Add(vertex);
            builder.Triangles.Add(vertex + 2);
            builder.Triangles.Add(vertex + 3);
        }
    }

    static float Hash(float value)
    {
        float x = Mathf.Sin(value * 12.9898f) * 43758.5453f;
        return x - Mathf.Floor(x);
    }
}
