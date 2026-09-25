using UnityEngine;

/// <summary>
/// 伝播雷撃専用エフェクトのランタイム。判定・ダメージは持たず、見た目の再生だけを担当する。
///
/// 1セグメント = from から to への短命（既定0.2秒）な電撃で、白い芯とシアンの柔らかな外側を
/// 2本の LineRenderer で描く。Prefab側で LineRenderer と Material をシリアライズ参照として
/// 配線する前提で、このクラス自体はランタイム生成物を作らない。
///
/// 契約:
/// - Play / PlaySegment は再生中でも当該セグメントを0から再開する。
/// - Stop / StopSegment は即座に隠す（フェードしない）。
/// - 自然終了後はセグメントが再利用可能なまま残る。IsPlaying が false になるだけで非アクティブ化しない。
/// - 受け取った from から to へ、距離によらず指定どおり描く（端点到達を保証する）。
/// - 呼び出し元の Transform を変更しない。LineRenderer のワールド座標だけを扱う。
/// - 同時再生は最大7セグメント。各セグメントは2描画層のため、見えない層を残さない低overdraw構成。
/// </summary>
[DisallowMultipleComponent]
public sealed class ChainLightningEffect : MonoBehaviour
{
    /// <summary>同時再生できるセグメントの上限。Quest向けに2層×7本で固定する。</summary>
    public const int MaximumSegments = 7;

    /// <summary>ポリラインの折れ点を更新し直す間隔（秒）。ちらつきの頻度になる。</summary>
    const float FlickerInterval = 0.05f;

    /// <summary>1セグメントの折れ点数の上限。</summary>
    const int MaximumPoints = 24;

    /// <summary>外部から見える描画層の最小セット。Prefab側で LineRenderer を配線する。</summary>
    [System.Serializable]
    struct SegmentRenderers
    {
        public LineRenderer outer;
        public LineRenderer core;
    }

    struct SegmentState
    {
        public bool active;
        public float elapsed;
        public Vector3 from;
        public Vector3 to;
        public int seed;
    }

    [SerializeField, Range(1, MaximumSegments)] int maxSegments = MaximumSegments;
    [SerializeField] SegmentRenderers[] segmentRenderers = new SegmentRenderers[MaximumSegments];
    [SerializeField, Min(0.02f)] float duration = 0.2f;
    [SerializeField, Range(3, MaximumPoints)] int pointCount = 9;
    [SerializeField, Min(0f)] float jitterRadius = 0.06f;
    [SerializeField, Min(0.001f)] float coreWidth = 0.018f;
    [SerializeField, Min(0.001f)] float glowWidth = 0.08f;
    [SerializeField, ColorUsage(true, true)] Color coreColor = new Color(1.4f, 1.5f, 1.6f, 1f);
    [SerializeField, ColorUsage(true, true)] Color glowColor = new Color(0.12f, 0.8f, 1.2f, 0.34f);

    readonly SegmentState[] states = new SegmentState[MaximumSegments];
    readonly Vector3[] scratchPoints = new Vector3[MaximumPoints];
    int nextSlot;

    /// <summary>いずれかのセグメントが再生中かどうか。</summary>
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

    /// <summary>実際に使うセグメント数。Inspectorの上限と配線済み配列の短い方。</summary>
    public int ActiveSegmentCount =>
        Mathf.Min(maxSegments, segmentRenderers == null ? 0 : segmentRenderers.Length);

    void OnValidate()
    {
        maxSegments = Mathf.Clamp(maxSegments, 1, MaximumSegments);
        duration = Mathf.Max(0.02f, duration);
        pointCount = Mathf.Clamp(pointCount, 3, MaximumPoints);
        jitterRadius = Mathf.Max(0f, jitterRadius);
        coreWidth = Mathf.Max(0.001f, coreWidth);
        glowWidth = Mathf.Max(0.001f, glowWidth);
    }

    void OnEnable()
    {
        if (!Application.isPlaying)
            return;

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

    void Update()
    {
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < ActiveSegmentCount; i++)
        {
            if (!states[i].active)
                continue;

            states[i].elapsed += Mathf.Max(0f, Time.deltaTime);
            if (states[i].elapsed >= duration)
            {
                DeactivateSegment(i);
                continue;
            }

            LayoutSegment(i, states[i].elapsed / duration);
        }
    }

    /// <summary>
    /// 空いているセグメントから順に再生する。繰り返し呼ぶと最大7セグメントまで同時再生し、
    /// 呼び出しのたびに当該セグメントは0から再開する。
    /// </summary>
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

    /// <summary>指定セグメントを from → to で0から再生する。</summary>
    public void PlaySegment(int segmentIndex, Vector3 from, Vector3 to)
    {
        if (!Application.isPlaying || !isActiveAndEnabled)
            return;
        if (segmentIndex < 0 || segmentIndex >= ActiveSegmentCount)
            return;

        if (segmentRenderers == null ||
            segmentRenderers[segmentIndex].core == null ||
            segmentRenderers[segmentIndex].outer == null)
        {
            return;
        }

        var state = states[segmentIndex];
        state.active = true;
        state.elapsed = 0f;
        state.from = from;
        state.to = to;
        state.seed = unchecked((int)(Time.realtimeSinceStartup * 1000f)) + segmentIndex * 97;
        states[segmentIndex] = state;

        SetSegmentVisible(segmentIndex, true);
        LayoutSegment(segmentIndex, 0f);
    }

    /// <summary>すべてのセグメントを即座に隠す。</summary>
    public void Stop()
    {
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < ActiveSegmentCount; i++)
            DeactivateSegment(i);
    }

    /// <summary>指定セグメントだけを即座に隠す。</summary>
    public void StopSegment(int segmentIndex)
    {
        if (!Application.isPlaying)
            return;
        if (segmentIndex < 0 || segmentIndex >= ActiveSegmentCount)
            return;

        DeactivateSegment(segmentIndex);
    }

    /// <summary>指定セグメントが再生中かどうか。</summary>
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

    void SetSegmentVisible(int segmentIndex, bool visible)
    {
        if (!Application.isPlaying)
            return;
        if (segmentRenderers == null)
            return;

        var segment = segmentRenderers[segmentIndex];
        if (segment.core != null)
            segment.core.enabled = visible;
        if (segment.outer != null)
            segment.outer.enabled = visible;
    }

    void LayoutSegment(int segmentIndex, float progress)
    {
        var segment = segmentRenderers[segmentIndex];
        var state = states[segmentIndex];

        int count = Mathf.Clamp(pointCount, 3, MaximumPoints);
        Vector3 delta = state.to - state.from;
        float length = delta.magnitude;
        Vector3 direction = length > 0.0001f ? delta / length : Vector3.forward;
        Vector3 side = Orthogonal(direction);

        int frame = Mathf.FloorToInt(state.elapsed / FlickerInterval);
        float brightness = 0.55f + 0.45f * Hash01(state.seed ^ 7919, frame);
        float envelope = OnsetAndDecay(progress) * brightness;

        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            Vector3 point = Vector3.Lerp(state.from, state.to, t);
            float bend = Mathf.Sin(t * Mathf.PI);
            float angle = Hash01(state.seed ^ 104729, frame * MaximumPoints + i) * Mathf.PI * 2f;
            float radius = jitterRadius * bend *
                (0.3f + 0.7f * Hash01(state.seed ^ 15485863, frame * MaximumPoints + i + 3));
            point += side * Mathf.Cos(angle) * radius +
                Vector3.Cross(side, direction) * Mathf.Sin(angle) * radius;
            scratchPoints[i] = point;
        }

        // 起点と終点は必ず指定座標に固定する。
        scratchPoints[0] = state.from;
        scratchPoints[count - 1] = state.to;

        float pulse = 0.92f + 0.16f * brightness;
        if (segment.core != null)
        {
            segment.core.positionCount = count;
            WritePositions(segment.core, count);
            segment.core.widthMultiplier = coreWidth * pulse;
            ApplyLineColor(segment.core, coreColor, envelope);
        }

        if (segment.outer != null)
        {
            segment.outer.positionCount = count;
            WritePositions(segment.outer, count);
            segment.outer.widthMultiplier = glowWidth * pulse;
            ApplyLineColor(segment.outer, glowColor, envelope);
        }
    }

    void WritePositions(LineRenderer line, int count)
    {
        for (int i = 0; i < count; i++)
            line.SetPosition(i, scratchPoints[i]);
    }

    static void ApplyLineColor(LineRenderer line, Color baseColor, float multiplier)
    {
        Color color = baseColor;
        color.a *= Mathf.Clamp01(multiplier);
        line.startColor = color;
        line.endColor = color;
    }

    static float OnsetAndDecay(float progress)
    {
        float onset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.28f, progress));
        float decay = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1f, progress));
        return Mathf.Clamp01(onset * decay);
    }

    static Vector3 Orthogonal(Vector3 direction)
    {
        Vector3 up = Mathf.Abs(direction.y) < 0.999f ? Vector3.up : Vector3.right;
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

#if UNITY_EDITOR
    /// <summary>エディタ専用: プレビュー用に指定セグメントを固定の再生位置で表示する（実行中は無効）。</summary>
    internal void ApplyEditorPreview(int segmentIndex, Vector3 from, Vector3 to, float progress)
    {
        if (Application.isPlaying)
            return;
        if (segmentIndex < 0 || segmentIndex >= ActiveSegmentCount)
            return;
        if (segmentRenderers == null ||
            segmentRenderers[segmentIndex].core == null ||
            segmentRenderers[segmentIndex].outer == null)
            return;

        states[segmentIndex].from = from;
        states[segmentIndex].to = to;
        states[segmentIndex].seed = 1234567 + segmentIndex * 97;
        states[segmentIndex].elapsed = Mathf.Clamp01(progress) * duration;
        SetEditorVisible(segmentIndex, true);
        LayoutSegment(segmentIndex, Mathf.Clamp01(progress));
    }

    /// <summary>エディタ専用: プレビュー表示をすべて消す。</summary>
    internal void ClearEditorPreview()
    {
        if (Application.isPlaying)
            return;
        for (int i = 0; i < ActiveSegmentCount; i++)
            SetEditorVisible(i, false);
    }

    void SetEditorVisible(int segmentIndex, bool visible)
    {
        if (Application.isPlaying)
            return;
        if (segmentRenderers == null)
            return;

        var segment = segmentRenderers[segmentIndex];
        if (segment.core != null)
            segment.core.enabled = visible;
        if (segment.outer != null)
            segment.outer.enabled = visible;
    }
#endif
}
