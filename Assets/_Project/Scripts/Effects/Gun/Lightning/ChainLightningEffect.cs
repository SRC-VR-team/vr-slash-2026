using UnityEngine;

/// <summary>
/// Standalone chain-lightning visual. It owns only rendering and does not perform gameplay queries,
/// damage, or target selection.
/// </summary>
[DisallowMultipleComponent]
public sealed class ChainLightningEffect : MonoBehaviour
{
    public const int MaximumSegments = 7;

    const string GeneratedRootName = "Chain Lightning Runtime (Generated)";
    const float FlickerInterval = 0.022f;
    const float PulseWidth = 0.045f;
    const float MaximumRuntimeDuration = 0.18f;
    const int MaximumPoints = 18;
    const int SparkCount = 10;
    const int SparkPointCount = 5;
    const int PrimarySparkCount = 2;
    const string FallbackShaderName = "Kujiraza/ChainLightningAdditive";

    [SerializeField] Material lineMaterial;
    [SerializeField, Range(1, MaximumSegments)] int maxSegments = MaximumSegments;
    [SerializeField, Min(0.04f)] float duration = 0.18f;
    [SerializeField, Range(9, MaximumPoints)] int pointCount = 14;
    [SerializeField, Min(0f)] float jitterRadius = 0.2f;
    [SerializeField, Min(0f)] float arcRadius = 0.28f;
    [SerializeField, Min(0.01f)] float linkFullWidthLength = 2.8f;
    [SerializeField, Range(0.1f, 1f)] float minWidthScale = 0.78f;
    [SerializeField, Min(0.001f)] float glowWidth = 0.38f;
    [SerializeField, Min(0.001f)] float haloWidth = 0.16f;
    [SerializeField, Min(0.001f)] float coreWidth = 0.048f;
    [SerializeField, Min(0.001f)] float sparkWidth = 0.024f;
    [SerializeField, Min(0.01f)] float sparkLength = 0.34f;
    [SerializeField, Min(0f)] float sparkContactOffset = 0.015f;
    [SerializeField, ColorUsage(true, true)] Color glowColor = new Color(0.02f, 0.55f, 3.4f, 0.48f);
    [SerializeField, ColorUsage(true, true)] Color haloColor = new Color(0.08f, 0.9f, 4.2f, 0.58f);
    [SerializeField, ColorUsage(true, true)] Color coreColor = new Color(1.05f, 1.2f, 1.4f, 1f);
    [SerializeField, ColorUsage(true, true)] Color sparkGlowColor = new Color(0.06f, 0.75f, 3.2f, 0.92f);

    static readonly Color CoreDisplayColor = new Color(1.1f, 1.35f, 1.6f, 1f);

    struct SegmentState
    {
        public bool active;
        public float elapsed;
        public Vector3 from;
        public Vector3 to;
        public int seed;
    }

    struct SparkArc
    {
        public Vector3 direction;
        public Vector3 bendDirection;
        public Vector3 twistDirection;
        public float length;
        public float bendAmount;
        public float twistAmount;
    }

    readonly SegmentState[] states = new SegmentState[MaximumSegments];
    readonly LineRenderer[] glowLines = new LineRenderer[MaximumSegments];
    readonly LineRenderer[] haloLines = new LineRenderer[MaximumSegments];
    readonly LineRenderer[] coreLines = new LineRenderer[MaximumSegments];
    readonly LineRenderer[][] sparkLines = new LineRenderer[SparkCount][];
    readonly Vector3[] scratchPoints = new Vector3[MaximumPoints];
    readonly Vector3[] scratchSparkPoints = new Vector3[SparkPointCount];
    readonly SparkArc[] scratchPrimarySparkArcs = new SparkArc[PrimarySparkCount];

    static readonly AnimationCurve BoltWidthCurve = new AnimationCurve(
        new Keyframe(0f, 0.38f),
        new Keyframe(0.12f, 0.82f),
        new Keyframe(0.35f, 1f),
        new Keyframe(0.68f, 0.9f),
        new Keyframe(0.9f, 0.62f),
        new Keyframe(1f, 0.3f)
    );
    static readonly AnimationCurve SparkTaperCurve = new AnimationCurve(
        new Keyframe(0f, 0.42f),
        new Keyframe(0.14f, 0.82f),
        new Keyframe(0.48f, 0.44f),
        new Keyframe(0.82f, 0.2f),
        new Keyframe(1f, 0.01f)
    );
    static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    static readonly int EdgeSoftnessId = Shader.PropertyToID("_EdgeSoftness");
    static readonly int PulseHeadId = Shader.PropertyToID("_PulseHead");
    static readonly int PulseWidthId = Shader.PropertyToID("_PulseWidth");
    static readonly int PulseStrengthId = Shader.PropertyToID("_PulseStrength");
    static readonly int HotCoreId = Shader.PropertyToID("_HotCore");

    Transform generatedRoot;
    Material runtimeMaterial;
    MaterialPropertyBlock propertyBlock;
    int nextSlot;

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
        Mathf.Clamp(maxSegments, 1, MaximumSegments);

    float EffectiveDuration => Mathf.Min(MaximumRuntimeDuration, Mathf.Max(0.04f, duration));

    public float SegmentDuration => EffectiveDuration;

    void OnValidate()
    {
        duration = Mathf.Max(0.04f, duration);
        pointCount = Mathf.Clamp(pointCount, 9, MaximumPoints);
        jitterRadius = Mathf.Max(0f, jitterRadius);
        arcRadius = Mathf.Max(0f, arcRadius);
        linkFullWidthLength = Mathf.Max(0.01f, linkFullWidthLength);
        minWidthScale = Mathf.Clamp(minWidthScale, 0.1f, 1f);
        glowWidth = Mathf.Max(0.001f, glowWidth);
        haloWidth = Mathf.Max(0.001f, haloWidth);
        coreWidth = Mathf.Max(0.001f, coreWidth);
        sparkWidth = Mathf.Max(0.001f, sparkWidth);
        sparkLength = Mathf.Max(0.01f, sparkLength);
        sparkContactOffset = Mathf.Max(0f, sparkContactOffset);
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
        state.from = from;
        state.to = to;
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
        for (int i = 0; i < SparkCount; i++)
        {
            if (sparkLines[i] != null)
                SetRendererVisible(sparkLines[i][segmentIndex], visible);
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
        Vector3 delta = state.to - state.from;
        float length = delta.magnitude;
        if (length < 0.0001f)
            return;

        Vector3 direction = delta / length;
        Vector3 side = Orthogonal(direction);
        Vector3 secondary = Vector3.Cross(direction, side).normalized;
        int count = Mathf.Clamp(pointCount, 9, MaximumPoints);
        int frame = Mathf.FloorToInt(state.elapsed / FlickerInterval);
        float brightness = 0.7f + 0.3f * Hash01(state.seed, frame);
        float envelope = OnsetAndDecay(progress) * brightness;
        float lengthScale = Mathf.Clamp(length / 1.1f, 0.65f, 1.35f);
        float widthScale = Mathf.Clamp(length / linkFullWidthLength, minWidthScale, 1f);
        float jitter = jitterRadius * lengthScale;
        float arcAngle = Hash01(state.seed ^ 65537, 97) * Mathf.PI * 2f;
        Vector3 arcDirection =
            (side * Mathf.Cos(arcAngle) + secondary * Mathf.Sin(arcAngle)).normalized;
        Vector3 organicDirection = Vector3.Cross(direction, arcDirection).normalized;
        float arcMagnitude = arcRadius * lengthScale *
            (0.85f + 0.38f * Hash01(state.seed ^ 15485863, 101));
        float organicMagnitude = arcMagnitude *
            (0.18f + 0.18f * Hash01(state.seed ^ 999983, 103));
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            Vector3 point = Vector3.Lerp(state.from, state.to, t);
            if (i == 0 || i == count - 1)
            {
                scratchPoints[i] = point;
                continue;
            }

            float bend = Mathf.Sin(t * Mathf.PI);
            bend *= bend;
            float arcEnvelope = bend;
            float organicEnvelope = Mathf.Sin(t * Mathf.PI * 2f) * bend;
            point += arcDirection * (arcMagnitude * arcEnvelope) +
                organicDirection * (organicMagnitude * organicEnvelope);

            float sideNoise = SmoothNoise(state.seed ^ 15485863, frame, t * 4.5f);
            float depthNoise = SmoothNoise(state.seed ^ 32452843, frame, t * 6f);
            scratchPoints[i] = point +
                side * (jitter * bend * sideNoise * 0.85f) +
                secondary * (jitter * bend * depthNoise * 0.3f);
        }

        scratchPoints[0] = state.from;
        scratchPoints[count - 1] = state.to;

        float pulse = 0.9f + 0.18f * brightness;
        GetPulseState(progress, out float pulseHead, out float pulseStrength);
        Color displayCoreColor = CoreDisplayColor;
        displayCoreColor.a *= coreColor.a;
        Color displayHaloColor = ForceElectricCyan(haloColor, 0.82f, 3.8f, 0.66f);
        Color displayGlowColor = ForceElectricCyan(glowColor, 0.7f, 3.1f, 0.58f);
        WriteLine(
            coreLines[segmentIndex],
            count,
            Mathf.Min(coreWidth * pulse * widthScale * 1.15f, 0.056f),
            displayCoreColor,
            envelope,
            7f,
            0.16f,
            pulseHead,
            pulseStrength * 0.3f
        );
        WriteLine(
            haloLines[segmentIndex],
            count,
            Mathf.Min(haloWidth * pulse * widthScale * 0.65f, 0.11f),
            displayHaloColor,
            envelope,
            1.35f,
            0.62f,
            pulseHead,
            pulseStrength * 0.18f
        );
        WriteLine(
            glowLines[segmentIndex],
            count,
            Mathf.Min(glowWidth * pulse * widthScale * 0.75f, 0.30f),
            displayGlowColor,
            envelope * 0.38f,
            1.1f,
            0.9f,
            pulseHead,
            pulseStrength * 0.1f
        );
        LayoutSparks(segmentIndex, progress, state, direction, side, secondary, frame);
    }

    void LayoutSparks(
        int segmentIndex,
        float progress,
        SegmentState state,
        Vector3 direction,
        Vector3 side,
        Vector3 secondary,
        int frame)
    {
        float life = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.54f, 0.84f, progress));
        float strength = life * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.06f, progress));
        if (strength <= 0.001f)
        {
            for (int i = 0; i < SparkCount; i++)
                SetRendererVisible(sparkLines[i][segmentIndex], false);
            return;
        }

        Vector3 sparkOrigin = state.to;
        float expansion = Mathf.SmoothStep(
            0f,
            1f,
            Mathf.InverseLerp(0.015f, 0.35f, progress)
        );
        int forkCount = 6 + Mathf.FloorToInt(Hash01(state.seed, 89) * 2f);
        float sparkReach = Mathf.Clamp(sparkLength * 1.7f, 0.36f, 0.62f) *
            lengthScaleForSparks(state);
        Color cyanSparkColor = ForceElectricCyan(sparkGlowColor, 0.72f, 3.2f, 0.92f);

        for (int i = 0; i < PrimarySparkCount; i++)
        {
            int sparkSeed = state.seed ^ (i * 31337 + 104729);
            float sideSign = Hash01(sparkSeed, 13) < 0.72f ? 1f : -1f;
            float lateral = i == 0
                ? Mathf.Lerp(-0.4f, 0.55f, Hash01(sparkSeed, 17))
                : sideSign * Mathf.Lerp(0.75f, 1.7f, Hash01(sparkSeed, 17));
            float depth = Mathf.Lerp(-0.65f, 0.9f, Hash01(sparkSeed, 19));
            Vector3 sparkDirection = (-direction + side * lateral + secondary * depth).normalized;
            float bendAngle = Hash01(sparkSeed, 23) * Mathf.PI * 2f;
            Vector3 bendDirection =
                (side * Mathf.Cos(bendAngle) + secondary * Mathf.Sin(bendAngle)).normalized;
            Vector3 twistDirection = Vector3.Cross(sparkDirection, bendDirection).normalized;
            float lengthVariation = i == 0
                ? Mathf.Lerp(0.65f, 1.05f, Hash01(sparkSeed, 31))
                : Mathf.Lerp(1.05f, 1.75f, Hash01(sparkSeed, 31));
            scratchPrimarySparkArcs[i] = new SparkArc
            {
                direction = sparkDirection,
                bendDirection = bendDirection,
                twistDirection = twistDirection,
                length = Mathf.Min(sparkReach * lengthVariation, 0.68f),
                bendAmount = Mathf.Lerp(0.12f, 0.3f, Hash01(sparkSeed, 37)),
                twistAmount = Mathf.Lerp(0.02f, 0.08f, Hash01(sparkSeed, 41))
            };
        }

        int coreSeed = state.seed ^ 104729;
        Vector3 coreDirection = (-direction +
            side * Mathf.Lerp(-0.22f, 0.22f, Hash01(coreSeed, 17)) +
            secondary * Mathf.Lerp(-0.22f, 0.22f, Hash01(coreSeed, 19))).normalized;
        Vector3 coreBend = Orthogonal(coreDirection);
        WriteSpark(
            sparkLines[0][segmentIndex],
            sparkOrigin,
            coreDirection,
            coreBend,
            Vector3.Cross(coreDirection, coreBend).normalized,
            sparkReach * 0.27f * expansion,
            0.06f,
            0.02f,
            Color.Lerp(Color.white, cyanSparkColor, 0.18f),
            strength,
            1.6f,
            11f,
            0.24f
        );

        for (int i = 0; i < PrimarySparkCount; i++)
        {
            int sparkSeed = state.seed ^ (i * 31337 + 104729);
            SparkArc arc = scratchPrimarySparkArcs[i];
            float sparkFlicker = 0.82f + 0.18f * Hash01(sparkSeed, frame + 43);
            WriteSpark(
                sparkLines[i + 1][segmentIndex],
                sparkOrigin,
                arc.direction,
                arc.bendDirection,
                arc.twistDirection,
                arc.length * expansion,
                arc.bendAmount,
                arc.twistAmount,
                Color.Lerp(cyanSparkColor, Color.white, Mathf.Lerp(0.28f, 0.72f, Hash01(sparkSeed, 47))),
                strength * sparkFlicker,
                Mathf.Lerp(0.65f, 1.3f, Hash01(sparkSeed, 53)),
                Mathf.Lerp(6f, 9f, Hash01(sparkSeed, 59)),
                Mathf.Lerp(0.3f, 0.5f, Hash01(sparkSeed, 61))
            );
        }

        for (int i = 0; i < SparkCount - 1 - PrimarySparkCount; i++)
        {
            LineRenderer line = sparkLines[i + PrimarySparkCount + 1][segmentIndex];
            if (i >= forkCount)
            {
                SetRendererVisible(line, false);
                continue;
            }

            int forkSeed = state.seed ^ (i * 65537 + 32452843);
            int parentIndex = Mathf.Min(
                Mathf.FloorToInt(Hash01(forkSeed, 17) * PrimarySparkCount),
                PrimarySparkCount - 1
            );
            SparkArc parent = scratchPrimarySparkArcs[parentIndex];
            float attachment = Mathf.Lerp(0.04f, 0.12f, Hash01(forkSeed, 19)) * expansion;
            Vector3 forkOrigin = EvaluateSparkArc(sparkOrigin, parent, attachment);
            Vector3 parentTangent = EvaluateSparkArcTangent(parent, attachment);
            Vector3 forkSide = Orthogonal(parentTangent);
            Vector3 forkDepth = Vector3.Cross(parentTangent, forkSide).normalized;
            float angle = (i + Hash01(forkSeed, 13) * 0.55f) * Mathf.PI * 2f / forkCount;
            Vector3 forkDirection = (
                -direction * Mathf.Lerp(0.15f, 0.75f, Hash01(forkSeed, 23)) +
                side * Mathf.Cos(angle) +
                secondary * Mathf.Sin(angle)
            ).normalized;
            Vector3 forkBend = (
                forkSide * Mathf.Lerp(-1f, 1f, Hash01(forkSeed, 31)) +
                forkDepth * Mathf.Lerp(-1f, 1f, Hash01(forkSeed, 37))
            ).normalized;
            if (forkBend.sqrMagnitude < 0.001f)
                forkBend = forkSide;
            Vector3 forkTwist = Vector3.Cross(forkDirection, forkBend).normalized;
            float forkFlicker = 0.8f + 0.2f * Hash01(forkSeed, frame + 41);
            WriteSpark(
                line,
                forkOrigin,
                forkDirection,
                forkBend,
                forkTwist,
                sparkReach * Mathf.Lerp(0.55f, 1.4f, Hash01(forkSeed, 43)) * expansion,
                Mathf.Lerp(0.015f, 0.06f, Hash01(forkSeed, 47)),
                Mathf.Lerp(0.005f, 0.025f, Hash01(forkSeed, 53)),
                Color.Lerp(cyanSparkColor, Color.white, Mathf.Lerp(0.18f, 0.42f, Hash01(forkSeed, 59))),
                strength * forkFlicker,
                Mathf.Lerp(1.2f, 2.4f, Hash01(forkSeed, 61)),
                Mathf.Lerp(3.2f, 5.2f, Hash01(forkSeed, 67)),
                0.85f
            );
        }
    }

    static Vector3 EvaluateSparkArc(Vector3 origin, SparkArc arc, float progress)
    {
        float t = Mathf.Clamp01(progress);
        float bend = Mathf.Sin(t * Mathf.PI) * arc.bendAmount;
        float twist = Mathf.Sin(t * Mathf.PI * 2f) * arc.twistAmount;
        return origin +
            arc.direction * (arc.length * t) +
            arc.bendDirection * (arc.length * bend) +
            arc.twistDirection * (arc.length * twist);
    }

    static Vector3 EvaluateSparkArcTangent(SparkArc arc, float progress)
    {
        float t = Mathf.Clamp01(progress);
        Vector3 tangent = arc.direction +
            arc.bendDirection * (arc.bendAmount * Mathf.PI * Mathf.Cos(t * Mathf.PI)) +
            arc.twistDirection * (arc.twistAmount * Mathf.PI * 2f * Mathf.Cos(t * Mathf.PI * 2f));
        return tangent.sqrMagnitude > 0.0001f ? tangent.normalized : arc.direction;
    }

    static float lengthScaleForSparks(SegmentState state)
    {
        return Mathf.Clamp((state.to - state.from).magnitude / 1.1f, 0.85f, 1.15f);
    }

    void WriteSpark(
        LineRenderer line,
        Vector3 origin,
        Vector3 direction,
        Vector3 bendDirection,
        Vector3 twistDirection,
        float length,
        float bendAmount,
        float twistAmount,
        Color color,
        float strength,
        float widthScale,
        float intensity,
        float edgeSoftness)
    {
        if (line == null)
            return;

        const int count = SparkPointCount;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            float arc = Mathf.Sin(t * Mathf.PI) * bendAmount;
            float twist = Mathf.Sin(t * Mathf.PI * 2f) * twistAmount;
            scratchSparkPoints[i] = origin +
                direction * (length * t) +
                bendDirection * (length * arc) +
                twistDirection * (length * twist);
        }

        scratchSparkPoints[0] = origin;
        line.positionCount = count;
        for (int i = 0; i < count; i++)
            line.SetPosition(i, scratchSparkPoints[i]);
        line.widthMultiplier = Mathf.Min(sparkWidth * widthScale * 1.65f, 0.075f);
        Color startColor = color;
        startColor.a *= Mathf.Clamp01(strength);
        Color endColor = color;
        endColor.a *= Mathf.Clamp01(strength) * 0.06f;
        line.startColor = startColor;
        line.endColor = endColor;
        ApplyProperties(line, intensity, edgeSoftness, -1f, 0f, 1f);
        line.enabled = strength > 0.001f;
    }

    void WriteLine(
        LineRenderer line,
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
            line.SetPosition(i, scratchPoints[i]);
        ApplyProperties(line, intensity, edgeSoftness, pulseHead, pulseStrength);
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
        Color color = baseColor;
        color.a *= Mathf.Clamp01(multiplier);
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
        float onset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.08f, progress));
        float decay = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 1f, progress));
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

        Material material = lineMaterial;
        if (material == null)
        {
            Shader shader = Shader.Find(FallbackShaderName);
            if (shader == null)
                return;
            runtimeMaterial = new Material(shader)
            {
                name = "Chain Lightning Runtime Material",
                hideFlags = HideFlags.HideAndDontSave,
                enableInstancing = true
            };
            material = runtimeMaterial;
        }

        RemoveStaleGeneratedRoot();
        generatedRoot = new GameObject(GeneratedRootName)
        {
            hideFlags = HideFlags.HideAndDontSave
        }.transform;
        generatedRoot.SetParent(transform, false);
        generatedRoot.gameObject.layer = gameObject.layer;
        propertyBlock = new MaterialPropertyBlock();

        for (int i = 0; i < SparkCount; i++)
        {
            if (sparkLines[i] == null)
                sparkLines[i] = new LineRenderer[MaximumSegments];
        }

        for (int i = 0; i < MaximumSegments; i++)
        {
            glowLines[i] = CreateLine(
                generatedRoot,
                "Segment " + i.ToString("00") + " Glow",
                material,
                0,
                1
            );
            haloLines[i] = CreateLine(
                generatedRoot,
                "Segment " + i.ToString("00") + " Halo",
                material,
                1,
                1
            );
            coreLines[i] = CreateLine(
                generatedRoot,
                "Segment " + i.ToString("00") + " Core",
                material,
                2,
                1
            );
            for (int sparkIndex = 0; sparkIndex < SparkCount; sparkIndex++)
            {
                sparkLines[sparkIndex][i] = CreateLine(
                    generatedRoot,
                    "Segment " + i.ToString("00") + " Spark " + sparkIndex.ToString("00"),
                    material,
                    3 + sparkIndex,
                    0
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
        int capVertices)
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
        line.numCornerVertices = sortingOrder < 3 ? 4 : 0;
        line.numCapVertices = sortingOrder < 3 ? 2 : capVertices;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        line.sortingOrder = sortingOrder;
        if (sortingOrder < 3)
            line.widthCurve = BoltWidthCurve;
        else
            line.widthCurve = SparkTaperCurve;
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
            if (glowLines[i] == null || haloLines[i] == null || coreLines[i] == null)
            {
                return false;
            }

            for (int sparkIndex = 0; sparkIndex < SparkCount; sparkIndex++)
            {
                if (sparkLines[sparkIndex] == null || sparkLines[sparkIndex][i] == null)
                    return false;
            }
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

        for (int i = 0; i < SparkCount; i++)
        {
            if (sparkLines[i] == null || sparkLines[i][segmentIndex] == null)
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
            for (int sparkIndex = 0; sparkIndex < SparkCount; sparkIndex++)
            {
                if (sparkLines[sparkIndex] != null)
                    sparkLines[sparkIndex][i] = null;
            }
        }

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

#if UNITY_EDITOR
    /// <summary>Editor-only static preview. Runtime playback remains authoritative in Play Mode.</summary>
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
        state.from = from;
        state.to = to;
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
