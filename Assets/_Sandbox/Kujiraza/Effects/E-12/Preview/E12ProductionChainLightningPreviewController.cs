using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class E12ProductionChainLightningPreviewController : MonoBehaviour
{
    public static readonly Vector3[] ChainPoints =
    {
        new Vector3(-0.90f, 0.20f, 0.15f),
        new Vector3(-0.28f, 0.48f, 0.60f),
        new Vector3(0.02f, -0.06f, 0.74f),
        new Vector3(0.45f, 0.48f, 0.42f),
        new Vector3(0.70f, -0.14f, 0.02f),
        new Vector3(1.08f, 0.28f, -0.42f)
    };

    const float LoopPadding = 0.22f;
    const float ShowcaseProgress = 0.28f;

    [SerializeField] ChainLightningEffect effect;
    [SerializeField] ChainLightningEffect effectB;
    [SerializeField] bool loopEnabled;

    float nextLoopAt;

    void Awake()
    {
        if (effect == null)
            effect = GetComponent<ChainLightningEffect>();
    }

    void OnEnable()
    {
        if (effect == null)
            effect = GetComponent<ChainLightningEffect>();

        if (Application.isPlaying)
            ReplayAll();
#if UNITY_EDITOR
        else
            ShowPreview(ShowcaseProgress);
#endif
    }

    void Update()
    {
        if (!Application.isPlaying)
            return;

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
            ReplayAll();
        if (keyboard != null && keyboard.digit1Key.wasPressedThisFrame)
            ReplayChain(effect, Vector3.zero);
        if (keyboard != null && keyboard.digit2Key.wasPressedThisFrame)
            ReplayChain(effectB, SecondInstanceOffset);
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            ReplayAll();
        if (keyboard != null && keyboard.sKey.wasPressedThisFrame)
            StopAll();
        if (keyboard != null && keyboard.lKey.wasPressedThisFrame)
        {
            loopEnabled = !loopEnabled;
            nextLoopAt = Time.time + TotalTimelineDuration;
        }

        if (loopEnabled && Time.time >= nextLoopAt)
            ReplayAll();
    }

    public void Replay()
    {
        ReplayAll();
    }

    public void ReplayAll()
    {
        ReplayChain(effect, Vector3.zero);
        ReplayChain(effectB, SecondInstanceOffset);
        nextLoopAt = Time.time + TotalTimelineDuration;
    }

    public void ReplayChain(ChainLightningEffect target, Vector3 offset)
    {
        if (target == null)
            return;

        target.Stop();
        int segmentCount = Mathf.Min(target.ActiveSegmentCount, ChainPoints.Length - 1);
        for (int i = 0; i < segmentCount; i++)
            target.PlaySegment(i, ChainPoints[i] + offset, ChainPoints[i + 1] + offset);
    }

    public void Stop()
    {
        StopAll();
    }

    public void StopAll()
    {
        if (effect != null)
            effect.Stop();
        if (effectB != null)
            effectB.Stop();
    }

#if UNITY_EDITOR
    /// <summary>Editor-only preview used by the deterministic capture harness.</summary>
    public void ShowPreview(float normalizedTime)
    {
        if (effect == null)
            effect = GetComponent<ChainLightningEffect>();
        if (effect == null)
            return;

        effect.ClearEditorPreview();
        int segmentCount = Mathf.Min(effect.ActiveSegmentCount, ChainPoints.Length - 1);
        float localProgress = Mathf.Clamp01(normalizedTime / 0.40f);
        for (int i = 0; i < segmentCount; i++)
        {
            effect.ApplyEditorPreview(
                i,
                ChainPoints[i],
                ChainPoints[i + 1],
                localProgress
            );
        }

        if (effectB == null)
            return;

        effectB.ClearEditorPreview();
        segmentCount = Mathf.Min(effectB.ActiveSegmentCount, ChainPoints.Length - 1);
        for (int i = 0; i < segmentCount; i++)
        {
            effectB.ApplyEditorPreview(
                i,
                ChainPoints[i] + SecondInstanceOffset,
                ChainPoints[i + 1] + SecondInstanceOffset,
                localProgress
            );
        }
    }
#endif

    float TotalTimelineDuration =>
        Mathf.Max(
            effect != null ? effect.SegmentDuration : 0.18f,
            effectB != null ? effectB.SegmentDuration : 0.18f
        ) +
        LoopPadding;

    Vector3 SecondInstanceOffset =>
        effect != null && effectB != null
            ? effectB.transform.position - effect.transform.position
            : Vector3.zero;
}
