using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class E12ChainLightningPreviewController : MonoBehaviour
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

    [SerializeField] E12ChainLightningEffect effect;
    [SerializeField] bool loopEnabled;

    float nextLoopAt;

    void Awake()
    {
        if (effect == null)
            effect = GetComponent<E12ChainLightningEffect>();
    }

    void OnEnable()
    {
        if (effect == null)
            effect = GetComponent<E12ChainLightningEffect>();

        if (Application.isPlaying)
            Replay();
        else
            ShowPreview(ShowcaseProgress);
    }

    void Update()
    {
        if (!Application.isPlaying)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
            Replay();
        if (keyboard != null && keyboard.sKey.wasPressedThisFrame)
            Stop();
        if (keyboard != null && keyboard.lKey.wasPressedThisFrame)
        {
            loopEnabled = !loopEnabled;
            nextLoopAt = Time.time + TotalTimelineDuration;
        }

        if (loopEnabled && Time.time >= nextLoopAt)
            Replay();
    }

    public void Replay()
    {
        if (effect == null)
            effect = GetComponent<E12ChainLightningEffect>();
        if (effect == null)
            return;

        effect.Stop();
        int segmentCount = Mathf.Min(effect.ActiveSegmentCount, ChainPoints.Length - 1);
        for (int i = 0; i < segmentCount; i++)
            effect.PlaySegment(i, ChainPoints[i], ChainPoints[i + 1]);
        nextLoopAt = Time.time + TotalTimelineDuration;
    }

    public void Stop()
    {
        if (effect != null)
            effect.Stop();
    }

    /// <summary>Editor-only preview used by the deterministic capture harness.</summary>
    public void ShowPreview(float normalizedTime)
    {
        if (Application.isPlaying)
            return;
        if (effect == null)
            effect = GetComponent<E12ChainLightningEffect>();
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
    }

    float TotalTimelineDuration =>
        (effect != null ? effect.SegmentDuration : 0.18f) +
        LoopPadding;
}
