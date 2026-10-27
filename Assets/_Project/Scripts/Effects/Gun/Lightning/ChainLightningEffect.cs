using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// E-12 Standalone chain-lightning visual. It owns only rendering and does not perform gameplay queries,
/// damage, or target selection.
/// </summary>
[DisallowMultipleComponent]
public sealed class ChainLightningEffect : MonoBehaviour, IPlayableEffect
{
    public const int MaximumSegments = 7;

    const string GeneratedRootName = "Chain Lightning Runtime (Generated)";
    const float FlickerInterval = 0.022f;
    const float WanderInterval = 0.055f;
    const float PulseWidth = 0.045f;
    const float MaximumRuntimeDuration = 0.18f;
    const int MinimumPoints = 12;
    const int MaximumPoints = 32;
    const int StrandCount = 2;
    const int FlashCount = 4;
    const int SparkCount = 6;
    const int TargetSparkCount = 4;
    const int StrandOffset = 0;
    const int FlashOffset = StrandOffset + StrandCount;
    const int SparkOffset = FlashOffset + FlashCount;
    const int ExtraCount = SparkOffset + SparkCount;
    const int WarmGradientKeyCount = 5;

    enum LineKind
    {
        Bolt,
        Strand,
        Flash,
        Spark
    }

    [SerializeField, FormerlySerializedAs("lineMaterial")] private Material _material;
    [SerializeField, Range(1, MaximumSegments), FormerlySerializedAs("maxSegments")] private int _maxSegments = MaximumSegments;
    [SerializeField, Min(0.04f), FormerlySerializedAs("duration")] private float _duration = 0.18f;
    [SerializeField, Range(MinimumPoints, MaximumPoints), FormerlySerializedAs("pointCount")] private int _pointCount = 26;
    [SerializeField, Min(0f), FormerlySerializedAs("jitterRadius")] private float _jitterRadius = 0.075f;
    [SerializeField, Min(0f), FormerlySerializedAs("zigzagRadius")] private float _zigzagRadius = 0.034f;
    [SerializeField, Min(0f), FormerlySerializedAs("arcRadius")] private float _arcRadius = 0.1f;
    [SerializeField, Min(0f), FormerlySerializedAs("strandSpread")] private float _strandSpread = 0.06f;
    [SerializeField, Min(0.01f), FormerlySerializedAs("linkFullWidthLength")] private float _linkFullWidthLength = 2.8f;
    [SerializeField, Range(0.1f, 1f), FormerlySerializedAs("minWidthScale")] private float _minWidthScale = 0.78f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("glowWidth")] private float _glowWidth = 0.24f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("haloWidth")] private float _haloWidth = 0.085f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("coreWidth")] private float _coreWidth = 0.022f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("strandWidth")] private float _strandWidth = 0.016f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("flashSize")] private float _flashSize = 0.2f;
    [SerializeField, Min(0.001f), FormerlySerializedAs("sparkWidth")] private float _sparkWidth = 0.011f;
    [SerializeField, Min(0.01f), FormerlySerializedAs("sparkLength")] private float _sparkLength = 0.3f;
    [SerializeField, Min(0f), FormerlySerializedAs("sparkContactOffset")] private float _sparkContactOffset = 0.03f;
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("glowColor")] private Color _glowColor = new Color(0.02f, 0.55f, 3.4f, 0.4f);
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("haloColor")] private Color _haloColor = new Color(0.08f, 0.62f, 4.2f, 0.7f);
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("coreColor")] private Color _coreColor = new Color(1.05f, 1.2f, 1.4f, 1f);
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("warmColor")] private Color _warmColor = new Color(1f, 0.8f, 0.25f, 0.85f);
    [SerializeField, ColorUsage(true, true), FormerlySerializedAs("sparkGlowColor")] private Color _sparkGlowColor = new Color(0.06f, 0.75f, 3.2f, 0.92f);

    static readonly Color CoreDisplayColor = new Color(1.1f, 1.35f, 1.6f, 1f);

    struct SegmentState
    {
        public bool active;
        public float elapsed;
        // 端点はこのエフェクトのローカル空間で保持し、親（銃）の移動に追従させる。
        public Vector3 from;
        public Vector3 to;
        public int seed;
    }

    struct SegmentFrame
    {
        public Vector3 direction;
        public Vector3 side;
        public Vector3 secondary;
        public float length;
        public float lengthScale;
        public int frame;
        public int wanderFrame;
    }

    readonly SegmentState[] states = new SegmentState[MaximumSegments];
    readonly LineRenderer[] glowLines = new LineRenderer[MaximumSegments];
    readonly LineRenderer[] haloLines = new LineRenderer[MaximumSegments];
    readonly LineRenderer[] coreLines = new LineRenderer[MaximumSegments];
    readonly LineRenderer[][] extraLines = new LineRenderer[ExtraCount][];
    readonly Vector3[] basePoints = new Vector3[MaximumPoints];
    readonly Vector3[] scratchPoints = new Vector3[MaximumPoints];
    readonly Vector3[] softPoints = new Vector3[MaximumPoints];
    readonly Vector3[] scratchFlashPoints = new Vector3[3];
    readonly GradientColorKey[] warmColorKeys = new GradientColorKey[WarmGradientKeyCount];
    readonly GradientAlphaKey[] warmAlphaKeys = new GradientAlphaKey[2];

    static readonly AnimationCurve BoltWidthCurve = new AnimationCurve(
        new Keyframe(0f, 0.55f),
        new Keyframe(0.08f, 0.9f),
        new Keyframe(0.35f, 1f),
        new Keyframe(0.7f, 0.92f),
        new Keyframe(0.94f, 0.8f),
        new Keyframe(1f, 0.6f)
    );
    static readonly AnimationCurve StrandWidthCurve = new AnimationCurve(
        new Keyframe(0f, 0.25f),
        new Keyframe(0.25f, 1f),
        new Keyframe(0.7f, 0.85f),
        new Keyframe(1f, 0.25f)
    );
    static readonly AnimationCurve FlashWidthCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(0.36f, 0.22f),
        new Keyframe(0.5f, 1f, 0f, 0f),
        new Keyframe(0.64f, 0.22f),
        new Keyframe(1f, 0f, 0f, 0f)
    );
    static readonly AnimationCurve SparkWidthCurve = new AnimationCurve(
        new Keyframe(0f, 0.15f),
        new Keyframe(1f, 1f)
    );
    static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    static readonly int EdgeSoftnessId = Shader.PropertyToID("_EdgeSoftness");
    static readonly int PulseHeadId = Shader.PropertyToID("_PulseHead");
    static readonly int PulseWidthId = Shader.PropertyToID("_PulseWidth");
    static readonly int PulseStrengthId = Shader.PropertyToID("_PulseStrength");
    static readonly int HotCoreId = Shader.PropertyToID("_HotCore");

    Transform generatedRoot;
    MaterialPropertyBlock propertyBlock;
    Gradient warmGradient;
    int nextSlot;
    bool loggedMissingReferenceError;

    public bool IsPlaying
    {
        get
        {
            for (int i = 0; i < ActiveSegmentCount; i++)
            {
                if (states[i].active)
                    return true;
            }
            return false;
        }
    }

    public int ActiveSegmentCount =>
        Mathf.Clamp(_maxSegments, 1, MaximumSegments);

    float EffectiveDuration => Mathf.Min(MaximumRuntimeDuration, Mathf.Max(0.04f, _duration));

    public float SegmentDuration => EffectiveDuration;

    void OnValidate()
    {
        _duration = Mathf.Max(0.04f, _duration);
        _pointCount = Mathf.Clamp(_pointCount, MinimumPoints, MaximumPoints);
        _jitterRadius = Mathf.Max(0f, _jitterRadius);
        _zigzagRadius = Mathf.Max(0f, _zigzagRadius);
        _arcRadius = Mathf.Max(0f, _arcRadius);
        _strandSpread = Mathf.Max(0f, _strandSpread);
        _linkFullWidthLength = Mathf.Max(0.01f, _linkFullWidthLength);
        _minWidthScale = Mathf.Clamp(_minWidthScale, 0.1f, 1f);
        _glowWidth = Mathf.Max(0.001f, _glowWidth);
        _haloWidth = Mathf.Max(0.001f, _haloWidth);
        _coreWidth = Mathf.Max(0.001f, _coreWidth);
        _strandWidth = Mathf.Max(0.001f, _strandWidth);
        _flashSize = Mathf.Max(0.001f, _flashSize);
        _sparkWidth = Mathf.Max(0.001f, _sparkWidth);
        _sparkLength = Mathf.Max(0.01f, _sparkLength);
        _sparkContactOffset = Mathf.Max(0f, _sparkContactOffset);
    }

    void OnEnable()
    {
        if (!Application.isPlaying)
            return;

        EnsureCreated();
        for (int i = 0; i < ActiveSegmentCount; i++)
        {
            if (!states[i].active)
                SetSegmentVisible(i, false);
        }
    }

    void OnDisable()
    {
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < ActiveSegmentCount; i++)
            DeactivateSegment(i);
    }

    void OnDestroy()
    {
        ClearGeneratedContent();
    }

    void Update()
    {
        Advance(Time.deltaTime);
    }

    internal void Advance(float deltaTime)
    {
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < ActiveSegmentCount; i++)
        {
            if (!states[i].active)
                continue;

            states[i].elapsed += Mathf.Max(0f, deltaTime);
            if (states[i].elapsed >= EffectiveDuration)
            {
                DeactivateSegment(i);
                continue;
            }

            LayoutSegment(i, states[i].elapsed / EffectiveDuration);
        }
    }

    public void Play() => Play(transform.position, transform.position + transform.forward);

    /// <summary>Plays from to using an available slot, wrapping when all slots are busy.</summary>
    public void Play(Vector3 from, Vector3 to)
    {
        if (!Application.isPlaying || !isActiveAndEnabled)
            return;

        int count = ActiveSegmentCount;
        if (count <= 0)
            return;

        PlaySegment(nextSlot % count, from, to);
        nextSlot = (nextSlot + 1) % count;
    }

    /// <summary>Restarts one segment at frame zero. Endpoints are world-space and exact.</summary>
    public void PlaySegment(int segmentIndex, Vector3 from, Vector3 to)
    {
        if (!Application.isPlaying || !isActiveAndEnabled)
            return;
        if (segmentIndex < 0 || segmentIndex >= ActiveSegmentCount)
            return;

        EnsureCreated();
        if (!HasCreatedLayers())
            return;

        BeginSegment(segmentIndex, from, to);

        SetSegmentVisible(segmentIndex, true);
        LayoutSegment(segmentIndex, 0f);
    }

    /// <summary>Immediately hides every segment.</summary>
    public void Stop()
    {
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < ActiveSegmentCount; i++)
            DeactivateSegment(i);
    }

    /// <summary>Immediately hides one segment.</summary>
    public void StopSegment(int segmentIndex)
    {
        if (!Application.isPlaying)
            return;
        if (segmentIndex < 0 || segmentIndex >= ActiveSegmentCount)
            return;

        DeactivateSegment(segmentIndex);
    }

    public bool IsSegmentPlaying(int segmentIndex)
    {
        return segmentIndex >= 0 &&
            segmentIndex < ActiveSegmentCount &&
            states[segmentIndex].active;
    }

    void DeactivateSegment(int segmentIndex)
    {
        states[segmentIndex].active = false;
        states[segmentIndex].elapsed = 0f;
        SetSegmentVisible(segmentIndex, false);
    }

    void BeginSegment(int segmentIndex, Vector3 from, Vector3 to)
    {
        SegmentState state = states[segmentIndex];
        state.active = true;
        state.elapsed = 0f;
        state.from = transform.InverseTransformPoint(from);
        state.to = transform.InverseTransformPoint(to);
        state.seed = NextSeed(segmentIndex);
        states[segmentIndex] = state;
    }

    static int NextSeed(int segmentIndex)
    {
        return unchecked(
            (int)(Time.frameCount * 73856093) ^
            (segmentIndex * 19349663) ^
            (int)(Time.realtimeSinceStartup * 1000f)
        );
    }

    void SetSegmentVisible(int segmentIndex, bool visible)
    {
        if (segmentIndex < 0 || segmentIndex >= ActiveSegmentCount)
            return;

        SetRendererVisible(glowLines[segmentIndex], visible);
        SetRendererVisible(haloLines[segmentIndex], visible);
        SetRendererVisible(coreLines[segmentIndex], visible);
        for (int i = 0; i < ExtraCount; i++)
        {
            if (extraLines[i] != null)
                SetRendererVisible(extraLines[i][segmentIndex], visible);
        }
    }

    static void SetRendererVisible(LineRenderer line, bool visible)
    {
        if (line != null)
            line.enabled = visible;
    }

    void LayoutSegment(int segmentIndex, float progress)
    {
        if (!HasSegmentRenderers(segmentIndex))
            return;

        progress = Mathf.Clamp01(progress);
        SegmentState state = states[segmentIndex];
        // LineRenderer はワールド座標で描くので、毎フレーム現在の姿勢でワールドへ戻す。
        state.from = transform.TransformPoint(state.from);
        state.to = transform.TransformPoint(state.to);
        Vector3 delta = state.to - state.from;
        float length = delta.magnitude;
        if (length < 0.0001f)
            return;

        var frame = new SegmentFrame
        {
            direction = delta / length,
            length = length,
            lengthScale = Mathf.Clamp(length / 1.1f, 0.65f, 1.35f),
            frame = Mathf.FloorToInt(state.elapsed / FlickerInterval),
            wanderFrame = Mathf.FloorToInt(state.elapsed / WanderInterval)
        };
        frame.side = Orthogonal(frame.direction);
        frame.secondary = Vector3.Cross(frame.direction, frame.side).normalized;

        int count = Mathf.Clamp(_pointCount, MinimumPoints, MaximumPoints);
        BuildBasePath(state, frame, count);
        BuildZigzagPath(state.seed ^ 15485863, frame, count, _zigzagRadius, 0f, 0f);
        for (int i = 0; i < count; i++)
            softPoints[i] = Vector3.Lerp(basePoints[i], scratchPoints[i], 0.3f);

        float brightness = 0.72f + 0.28f * Hash01(state.seed, frame.frame);
        float envelope = OnsetAndDecay(progress) * brightness;
        float widthScale = Mathf.Clamp(length / _linkFullWidthLength, _minWidthScale, 1f);
        float pulse = 0.9f + 0.18f * brightness;
        GetPulseState(progress, out float pulseHead, out float pulseStrength);

        Color displayCoreColor = CoreDisplayColor;
        displayCoreColor.a *= _coreColor.a;
        Color displayHaloColor = ForceElectricCyan(_haloColor, 0.55f, 3.8f, 0.6f);
        Color displayGlowColor = ForceElectricCyan(_glowColor, 0.62f, 3.1f, 0.4f);

        WriteLine(
            coreLines[segmentIndex],
            scratchPoints,
            count,
            Mathf.Min(_coreWidth * pulse * widthScale, 0.04f),
            displayCoreColor,
            envelope,
            6f,
            0.2f,
            pulseHead,
            pulseStrength * 0.3f
        );

        int warmSeed = state.seed ^ (frame.wanderFrame * 7919 + 613);
        float warmCenter = Mathf.Lerp(0.3f, 0.72f, Hash01(warmSeed, 3));
        float warmSpan = Mathf.Lerp(0.1f, 0.2f, Hash01(warmSeed, 5));
        float warmAmount = Hash01(warmSeed, 7) < 0.85f
            ? Mathf.Lerp(0.7f, 1f, Hash01(warmSeed, 11))
            : 0f;
        WriteLine(
            haloLines[segmentIndex],
            softPoints,
            count,
            Mathf.Min(_haloWidth * pulse * widthScale, 0.12f),
            displayHaloColor,
            envelope,
            1.6f,
            0.55f,
            pulseHead,
            pulseStrength * 0.18f
        );
        ApplyWarmGradient(
            haloLines[segmentIndex],
            displayHaloColor,
            _warmColor,
            envelope,
            warmCenter,
            warmSpan,
            warmAmount
        );

        WriteLine(
            glowLines[segmentIndex],
            basePoints,
            count,
            Mathf.Min(_glowWidth * pulse * widthScale, 0.3f),
            displayGlowColor,
            envelope * 0.34f,
            1.1f,
            0.9f,
            pulseHead,
            pulseStrength * 0.1f
        );
        ApplyWarmGradient(
            glowLines[segmentIndex],
            displayGlowColor,
            _warmColor,
            envelope * 0.34f,
            warmCenter,
            warmSpan * 1.3f,
            warmAmount * 0.85f
        );

        LayoutStrands(segmentIndex, progress, state, frame, count, widthScale, displayHaloColor,
            warmCenter, warmSpan, warmAmount);
        LayoutFlashes(segmentIndex, progress, state, frame);
        LayoutSparks(segmentIndex, progress, state, frame);
    }

    void BuildBasePath(SegmentState state, SegmentFrame frame, int count)
    {
        float arcAngle = Hash01(state.seed ^ 65537, 97) * Mathf.PI * 2f;
        Vector3 arcDirection =
            (frame.side * Mathf.Cos(arcAngle) + frame.secondary * Mathf.Sin(arcAngle)).normalized;
        float arcMagnitude = _arcRadius * frame.lengthScale *
            (0.6f + 0.6f * Hash01(state.seed ^ 15485863, 101));
        float wander = _jitterRadius * frame.lengthScale;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            Vector3 point = Vector3.Lerp(state.from, state.to, t);
            if (i == 0 || i == count - 1)
            {
                basePoints[i] = point;
                continue;
            }

            float bend = Mathf.Sin(t * Mathf.PI);
            float wanderEnvelope = Mathf.Sqrt(bend);
            float sideNoise = SmoothNoise(state.seed ^ 32452843, frame.wanderFrame, t * 3.4f);
            float depthNoise = SmoothNoise(state.seed ^ 49979687, frame.wanderFrame, t * 2.6f);
            basePoints[i] = point +
                arcDirection * (arcMagnitude * bend * bend) +
                frame.side * (wander * wanderEnvelope * sideNoise) +
                frame.secondary * (wander * wanderEnvelope * depthNoise * 0.6f);
        }

        basePoints[0] = state.from;
        basePoints[count - 1] = state.to;
    }

    /// <summary>
    /// Writes basePoints plus a sharp per-point zigzag into scratchPoints. The optional
    /// offset pulls a strand away from the main bolt while keeping both endpoints welded.
    /// </summary>
    void BuildZigzagPath(
        int seed,
        SegmentFrame frame,
        int count,
        float radius,
        float spread,
        float spreadFrequency)
    {
        float amplitude = radius * frame.lengthScale;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            if (i == 0 || i == count - 1)
            {
                scratchPoints[i] = basePoints[i];
                continue;
            }

            float envelope = Mathf.Sqrt(Mathf.Sin(t * Mathf.PI));
            float sideKick = SharpSigned(Hash01(seed, frame.frame * 131 + i));
            float depthKick = SharpSigned(Hash01(seed ^ 7368787, frame.frame * 131 + i));
            Vector3 point = basePoints[i] +
                frame.side * (amplitude * envelope * sideKick) +
                frame.secondary * (amplitude * envelope * depthKick * 0.55f);

            if (spread > 0f)
            {
                float spreadEnvelope = Mathf.Sin(t * Mathf.PI);
                float spreadSide = SmoothNoise(seed ^ 86028121, frame.wanderFrame, t * spreadFrequency);
                float spreadDepth = SmoothNoise(seed ^ 104395301, frame.wanderFrame, t * spreadFrequency);
                point += frame.side * (spread * spreadEnvelope * spreadSide) +
                    frame.secondary * (spread * spreadEnvelope * spreadDepth * 0.7f);
            }

            scratchPoints[i] = point;
        }
    }

    void LayoutStrands(
        int segmentIndex,
        float progress,
        SegmentState state,
        SegmentFrame frame,
        int count,
        float widthScale,
        Color cyan,
        float warmCenter,
        float warmSpan,
        float warmAmount)
    {
        float life = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.1f, progress)) *
            (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.86f, progress)));

        for (int i = 0; i < StrandCount; i++)
        {
            LineRenderer line = extraLines[StrandOffset + i][segmentIndex];
            int strandSeed = state.seed ^ (i * 2654435 + 97531);
            float flicker = Hash01(strandSeed, frame.frame + 211);
            float strength = life * (flicker < 0.22f ? 0.12f : Mathf.Lerp(0.55f, 1f, flicker));
            if (strength <= 0.01f)
            {
                SetRendererVisible(line, false);
                continue;
            }

            BuildZigzagPath(
                strandSeed,
                frame,
                count,
                _zigzagRadius * 1.15f,
                _strandSpread * frame.lengthScale * Mathf.Lerp(0.7f, 1.3f, Hash01(strandSeed, 5)),
                Mathf.Lerp(2.2f, 4.2f, Hash01(strandSeed, 9))
            );

            Color color = Color.Lerp(cyan, Color.white, 0.35f);
            color.a = 1f;
            WriteLine(
                line,
                scratchPoints,
                count,
                _strandWidth * widthScale * Mathf.Lerp(0.75f, 1.2f, Hash01(strandSeed, 13)),
                color,
                strength,
                2.6f,
                0.38f,
                -1f,
                0f
            );
            float strandWarm = i == 0 ? warmAmount : warmAmount * 0.5f;
            ApplyWarmGradient(line, color, _warmColor, strength, warmCenter, warmSpan * 1.4f, strandWarm);
            line.enabled = true;
        }
    }

    /// <summary>
    /// Four-point contact glint at the struck target: a main cross plus a smaller diagonal cross.
    /// Only the target side flashes so shared chain nodes read as one star.
    /// </summary>
    void LayoutFlashes(int segmentIndex, float progress, SegmentState state, SegmentFrame frame)
    {
        GetViewAxes(frame, out Vector3 right, out Vector3 up, out Vector3 toViewer);
        float onset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.05f, progress));
        float life = onset * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.14f, 0.62f, progress)));
        int starSeed = state.seed ^ 1299709;
        float flicker = 0.75f + 0.25f * Hash01(starSeed, frame.frame + 17);
        float size = _flashSize * Mathf.Clamp(frame.lengthScale, 0.85f, 1.15f) *
            Mathf.Lerp(0.8f, 1.15f, Hash01(starSeed, frame.frame + 29)) *
            Mathf.Lerp(0.75f, 1f, life);
        float angle = Mathf.Lerp(-0.3f, 0.3f, Hash01(starSeed, frame.frame + 31));
        // Lift the glint off the struck surface so the hot center is not swallowed by the target.
        Vector3 center = state.to + toViewer * Mathf.Min(_flashSize * 0.4f, 0.08f);

        for (int i = 0; i < FlashCount; i++)
        {
            LineRenderer line = extraLines[FlashOffset + i][segmentIndex];
            if (life <= 0.01f)
            {
                SetRendererVisible(line, false);
                continue;
            }

            bool diagonal = i >= 2;
            float armAngle = angle + (i % 2) * Mathf.PI * 0.5f + (diagonal ? Mathf.PI * 0.25f : 0f);
            Vector3 axis = right * Mathf.Cos(armAngle) + up * Mathf.Sin(armAngle);
            float armLength = size * (diagonal ? 0.4f : (i == 0 ? 1f : 0.78f));
            scratchFlashPoints[0] = center - axis * armLength;
            scratchFlashPoints[1] = center;
            scratchFlashPoints[2] = center + axis * armLength;
            line.positionCount = 3;
            for (int p = 0; p < 3; p++)
                line.SetPosition(p, scratchFlashPoints[p]);
            line.widthMultiplier = Mathf.Min(size * (diagonal ? 0.2f : 0.32f), 0.08f);
            Color color = diagonal ? new Color(0.1f, 0.55f, 1f, 1f) : new Color(0.2f, 0.72f, 1f, 1f);
            ApplyLineColor(line, color, life * flicker * (diagonal ? 0.55f : 0.85f));
            ApplyProperties(line, diagonal ? 1.6f : 2.2f, 0.78f, -1f, 0f, diagonal ? 0.25f : 0.7f);
            line.enabled = true;
        }
    }

    void LayoutSparks(int segmentIndex, float progress, SegmentState state, SegmentFrame frame)
    {
        Color cyanSpark = ForceElectricCyan(_sparkGlowColor, 0.75f, 3.2f, 1f);
        float reach = _sparkLength * Mathf.Clamp(frame.lengthScale, 0.85f, 1.15f);

        for (int i = 0; i < SparkCount; i++)
        {
            LineRenderer line = extraLines[SparkOffset + i][segmentIndex];
            bool atTarget = i < TargetSparkCount;
            int sparkSeed = state.seed ^ (i * 40503 + 1103515);
            float start = Mathf.Lerp(0f, 0.16f, Hash01(sparkSeed, 3));
            float span = Mathf.Lerp(0.4f, 0.7f, Hash01(sparkSeed, 5));
            float local = (progress - start) / span;
            if (local <= 0f || local >= 1f)
            {
                SetRendererVisible(line, false);
                continue;
            }

            Vector3 origin = atTarget ? state.to : state.from;
            Vector3 bias = atTarget ? frame.direction : -frame.direction;
            float theta = Hash01(sparkSeed, 7) * Mathf.PI * 2f;
            float z = Mathf.Lerp(-1f, 1f, Hash01(sparkSeed, 11));
            float ring = Mathf.Sqrt(1f - z * z);
            Vector3 random = frame.side * (ring * Mathf.Cos(theta)) +
                frame.secondary * (ring * Mathf.Sin(theta)) +
                frame.direction * z;
            Vector3 direction = (random + bias * 0.45f).normalized;

            float travel = reach * Mathf.Lerp(0.45f, 1.1f, Hash01(sparkSeed, 13)) * (atTarget ? 1f : 0.7f);
            float eased = 1f - (1f - local) * (1f - local);
            float headDistance = _sparkContactOffset + travel * eased;
            float streak = Mathf.Lerp(0.035f, 0.08f, Hash01(sparkSeed, 17)) * (1f - 0.5f * local);
            float tailDistance = Mathf.Max(_sparkContactOffset, headDistance - streak);

            line.positionCount = 2;
            line.SetPosition(0, origin + direction * tailDistance);
            line.SetPosition(1, origin + direction * headDistance);
            line.widthMultiplier = _sparkWidth * Mathf.Lerp(0.9f, 1.5f, Hash01(sparkSeed, 19));

            float fade = 1f - local * local;
            float flicker = 0.7f + 0.3f * Hash01(sparkSeed, frame.frame + 23);
            Color head = Color.Lerp(cyanSpark, Color.white, Mathf.Lerp(0.15f, 0.45f, Hash01(sparkSeed, 29)));
            if (Hash01(sparkSeed, 31) < 0.25f)
                head = Color.Lerp(head, _warmColor, 0.6f);
            head.a = Mathf.Clamp01(fade * flicker);
            Color tail = head;
            tail.a *= 0.1f;
            line.startColor = tail;
            line.endColor = head;
            ApplyProperties(line, 4.5f, 0.45f, -1f, 0f, 0.5f);
            line.enabled = true;
        }
    }

    void GetViewAxes(SegmentFrame frame, out Vector3 right, out Vector3 up, out Vector3 toViewer)
    {
        Camera view = Camera.main;
        if (view != null)
        {
            Transform viewTransform = view.transform;
            right = viewTransform.right;
            up = viewTransform.up;
            toViewer = -viewTransform.forward;
            return;
        }

        right = frame.side;
        up = frame.secondary;
        toViewer = -frame.direction;
    }

    void WriteLine(
        LineRenderer line,
        Vector3[] points,
        int count,
        float width,
        Color color,
        float envelope,
        float intensity,
        float edgeSoftness,
        float pulseHead,
        float pulseStrength)
    {
        if (line == null)
            return;

        line.widthMultiplier = width;
        ApplyLineColor(line, color, envelope);
        line.positionCount = count;
        for (int i = 0; i < count; i++)
            line.SetPosition(i, points[i]);
        ApplyProperties(line, intensity, edgeSoftness, pulseHead, pulseStrength);
    }

    void ApplyWarmGradient(
        LineRenderer line,
        Color baseColor,
        Color warm,
        float envelope,
        float center,
        float span,
        float amount)
    {
        if (line == null || amount <= 0.001f)
            return;

        warmGradient ??= new Gradient();
        Color mixed = Color.Lerp(ClampColor(baseColor), ClampColor(warm), amount);
        float start = Mathf.Clamp(center - span, 0.02f, 0.96f);
        float end = Mathf.Clamp(center + span, start + 0.02f, 0.98f);
        warmColorKeys[0] = new GradientColorKey(ClampColor(baseColor), 0f);
        warmColorKeys[1] = new GradientColorKey(ClampColor(baseColor), start);
        warmColorKeys[2] = new GradientColorKey(mixed, (start + end) * 0.5f);
        warmColorKeys[3] = new GradientColorKey(ClampColor(baseColor), end);
        warmColorKeys[4] = new GradientColorKey(ClampColor(baseColor), 1f);
        float alpha = Mathf.Clamp01(baseColor.a * Mathf.Clamp01(envelope));
        warmAlphaKeys[0] = new GradientAlphaKey(alpha, 0f);
        warmAlphaKeys[1] = new GradientAlphaKey(alpha, 1f);
        warmGradient.SetKeys(warmColorKeys, warmAlphaKeys);
        line.colorGradient = warmGradient;
    }

    /// <summary>Line vertex colors are LDR; brightness comes from the shader intensity.</summary>
    static Color ClampColor(Color color)
    {
        color.r = Mathf.Clamp01(color.r);
        color.g = Mathf.Clamp01(color.g);
        color.b = Mathf.Clamp01(color.b);
        return color;
    }

    void ApplyProperties(
        LineRenderer line,
        float intensity,
        float edgeSoftness,
        float pulseHead,
        float pulseStrength,
        float hotCore = 0f)
    {
        propertyBlock ??= new MaterialPropertyBlock();
        propertyBlock.SetFloat(IntensityId, intensity);
        propertyBlock.SetFloat(EdgeSoftnessId, edgeSoftness);
        propertyBlock.SetFloat(PulseHeadId, pulseHead);
        propertyBlock.SetFloat(PulseWidthId, PulseWidth);
        propertyBlock.SetFloat(PulseStrengthId, pulseStrength);
        propertyBlock.SetFloat(HotCoreId, hotCore);
        line.SetPropertyBlock(propertyBlock);
    }

    static void ApplyLineColor(LineRenderer line, Color baseColor, float multiplier)
    {
        Color color = ClampColor(baseColor);
        color.a = Mathf.Clamp01(baseColor.a * Mathf.Clamp01(multiplier));
        line.startColor = color;
        line.endColor = color;
    }

    static Color ForceElectricCyan(Color color, float minGreen, float minBlue, float minAlpha)
    {
        color.r = Mathf.Min(color.r, 0.08f);
        color.g = Mathf.Max(color.g, minGreen);
        color.b = Mathf.Max(color.b, minBlue);
        color.a = Mathf.Max(color.a, minAlpha);
        return color;
    }

    static float OnsetAndDecay(float progress)
    {
        float onset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.06f, progress));
        float decay = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, progress));
        return Mathf.Clamp01(onset * decay);
    }

    static void GetPulseState(float progress, out float pulseHead, out float pulseStrength)
    {
        float travel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.78f, progress));
        pulseHead = Mathf.Lerp(-0.18f, 1.18f, travel);

        float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.14f, progress));
        float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.74f, 0.98f, progress));
        pulseStrength = Mathf.Clamp01(fadeIn * fadeOut);
    }

    static Vector3 Orthogonal(Vector3 direction)
    {
        Vector3 up = Mathf.Abs(direction.y) < 0.92f ? Vector3.up : Vector3.right;
        return Vector3.Cross(direction, up).normalized;
    }

    /// <summary>Maps 0..1 to -1..1 while pushing values away from zero for crisp kinks.</summary>
    static float SharpSigned(float value01)
    {
        float signed = value01 * 2f - 1f;
        return Mathf.Sign(signed) * (0.3f + 0.7f * Mathf.Abs(signed));
    }

    static float Hash01(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            return (h & 0xFFFF) / 65535f;
        }
    }

    static float SmoothNoise(int seed, int frame, float coordinate)
    {
        int segment = Mathf.FloorToInt(coordinate);
        float blend = coordinate - segment;
        blend = blend * blend * (3f - 2f * blend);
        float first = Hash01(seed, frame * 97 + segment) * 2f - 1f;
        float second = Hash01(seed, frame * 97 + segment + 1) * 2f - 1f;
        return Mathf.Lerp(first, second, blend);
    }

    void EnsureCreated()
    {
        if (HasCreatedLayers())
            return;

        if (!Application.isPlaying && !gameObject.scene.IsValid())
            return;

#if UNITY_EDITOR
        if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this))
            return;
#endif

        if (_material == null)
        {
            if (!loggedMissingReferenceError)
            {
                loggedMissingReferenceError = true;
                Debug.LogError("[ChainLightningEffect] Material 参照が未設定のため生成しません。", this);
            }
            return;
        }
        Material material = _material;

        RemoveStaleGeneratedRoot();
        generatedRoot = new GameObject(GeneratedRootName)
        {
            hideFlags = HideFlags.HideAndDontSave
        }.transform;
        generatedRoot.SetParent(transform, false);
        generatedRoot.gameObject.layer = gameObject.layer;
        propertyBlock = new MaterialPropertyBlock();

        for (int i = 0; i < ExtraCount; i++)
        {
            if (extraLines[i] == null)
                extraLines[i] = new LineRenderer[MaximumSegments];
        }

        for (int i = 0; i < MaximumSegments; i++)
        {
            string prefix = "Segment " + i.ToString("00");
            glowLines[i] = CreateLine(generatedRoot, prefix + " Glow", material, 0, LineKind.Bolt);
            haloLines[i] = CreateLine(generatedRoot, prefix + " Halo", material, 1, LineKind.Bolt);
            for (int strand = 0; strand < StrandCount; strand++)
            {
                extraLines[StrandOffset + strand][i] = CreateLine(
                    generatedRoot,
                    prefix + " Strand " + strand.ToString("00"),
                    material,
                    2,
                    LineKind.Strand
                );
            }
            coreLines[i] = CreateLine(generatedRoot, prefix + " Core", material, 3, LineKind.Bolt);
            for (int flash = 0; flash < FlashCount; flash++)
            {
                extraLines[FlashOffset + flash][i] = CreateLine(
                    generatedRoot,
                    prefix + " Flash " + flash.ToString("00"),
                    material,
                    4,
                    LineKind.Flash
                );
            }
            for (int spark = 0; spark < SparkCount; spark++)
            {
                extraLines[SparkOffset + spark][i] = CreateLine(
                    generatedRoot,
                    prefix + " Spark " + spark.ToString("00"),
                    material,
                    5,
                    LineKind.Spark
                );
            }
        }

        SetVisible(false);
    }

    static LineRenderer CreateLine(
        Transform parent,
        string name,
        Material material,
        int sortingOrder,
        LineKind kind)
    {
        var child = new GameObject(name)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        child.transform.SetParent(parent, false);
        child.layer = parent.gameObject.layer;

        var line = child.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.numCornerVertices = kind == LineKind.Bolt ? 2 : kind == LineKind.Strand ? 1 : 0;
        line.numCapVertices = kind == LineKind.Bolt ? 2 : 0;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        line.sortingOrder = sortingOrder;
        line.widthCurve = kind switch
        {
            LineKind.Strand => StrandWidthCurve,
            LineKind.Flash => FlashWidthCurve,
            LineKind.Spark => SparkWidthCurve,
            _ => BoltWidthCurve
        };
        line.positionCount = 2;
        line.enabled = false;
        return line;
    }

    bool HasCreatedLayers()
    {
        if (generatedRoot == null)
            return false;

        for (int i = 0; i < ActiveSegmentCount; i++)
        {
            if (!HasSegmentRenderers(i))
                return false;
        }
        return true;
    }

    bool HasSegmentRenderers(int segmentIndex)
    {
        if (segmentIndex < 0 ||
            segmentIndex >= ActiveSegmentCount ||
            glowLines[segmentIndex] == null ||
            haloLines[segmentIndex] == null ||
            coreLines[segmentIndex] == null)
            return false;

        for (int i = 0; i < ExtraCount; i++)
        {
            if (extraLines[i] == null || extraLines[i][segmentIndex] == null)
                return false;
        }

        return true;
    }

    void SetVisible(bool visible)
    {
        for (int i = 0; i < ActiveSegmentCount; i++)
            SetSegmentVisible(i, visible);
    }

    void RemoveStaleGeneratedRoot()
    {
        Transform staleRoot = transform.Find(GeneratedRootName);
        if (staleRoot == null || staleRoot.hideFlags != HideFlags.HideAndDontSave)
            return;

        staleRoot.gameObject.SetActive(false);
        DestroyRuntimeObject(staleRoot.gameObject);
    }

    void ClearGeneratedContent()
    {
        if (generatedRoot != null)
        {
            generatedRoot.gameObject.SetActive(false);
            generatedRoot.name = GeneratedRootName + " (Destroying)";
            DestroyRuntimeObject(generatedRoot.gameObject);
            generatedRoot = null;
        }

        for (int i = 0; i < MaximumSegments; i++)
        {
            glowLines[i] = null;
            haloLines[i] = null;
            coreLines[i] = null;
            for (int extra = 0; extra < ExtraCount; extra++)
            {
                if (extraLines[extra] != null)
                    extraLines[extra][i] = null;
            }
        }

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

#if UNITY_EDITOR
    /// <summary>Editor-only static preview. Runtime playback remains authoritative in Play Mode.</summary>
    internal void ApplyEditorPreview(float progress)
    {
        ApplyEditorPreview(0, transform.position, transform.position + transform.forward, progress);
    }

    internal void ApplyEditorPreview(int segmentIndex, Vector3 from, Vector3 to, float progress)
    {
        if (Application.isPlaying)
            return;
        if (segmentIndex < 0 || segmentIndex >= ActiveSegmentCount)
            return;

        EnsureCreated();
        if (!HasSegmentRenderers(segmentIndex))
            return;

        SegmentState state = states[segmentIndex];
        state.active = false;
        state.from = transform.InverseTransformPoint(from);
        state.to = transform.InverseTransformPoint(to);
        state.seed = 1234567 + segmentIndex * 7919;
        state.elapsed = Mathf.Clamp01(progress) * EffectiveDuration;
        states[segmentIndex] = state;
        SetSegmentVisible(segmentIndex, true);
        LayoutSegment(segmentIndex, Mathf.Clamp01(progress));
    }

    internal void ClearEditorPreview()
    {
        if (Application.isPlaying)
            return;

        for (int i = 0; i < ActiveSegmentCount; i++)
            SetSegmentVisible(i, false);
    }
#endif
}
