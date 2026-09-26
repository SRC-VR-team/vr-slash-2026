using System.Collections;
using System.Text;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class E12ProductionValidationRunner : MonoBehaviour
{
    [SerializeField] ChainLightningEffect effectA;
    [SerializeField] ChainLightningEffect effectB;
    [SerializeField] bool runOnStart;

    bool running;

    void Start()
    {
        if (runOnStart)
            StartValidation();
    }

    public void StartValidation()
    {
        if (running)
            return;

        StartCoroutine(RunValidation());
    }

    IEnumerator RunValidation()
    {
        running = true;
        int failures = 0;
        var details = new StringBuilder();
        E12ProductionChainLightningPreviewController previewController =
            Object.FindAnyObjectByType<E12ProductionChainLightningPreviewController>();
        bool previewWasEnabled = previewController != null && previewController.enabled;
        if (previewWasEnabled)
            previewController.enabled = false;

        if (effectA == null || effectB == null)
        {
            Debug.LogError("[E12ProductionValidation] FAIL missing effect references", this);
            if (previewWasEnabled)
                previewController.enabled = true;
            running = false;
            yield break;
        }

        effectA.Stop();
        effectB.Stop();
        Vector3 startPosition = effectA.transform.position;
        Vector3 startScale = effectA.transform.localScale;

        effectA.PlaySegment(0, new Vector3(-0.9f, 0.2f, 0.15f), new Vector3(-0.28f, 0.48f, 0.6f));
        Check(effectA.IsSegmentPlaying(0), "A PlaySegment", ref failures, details);

        int childrenAfterStart = CountDescendants(effectA.transform);
        effectA.PlaySegment(0, new Vector3(-0.9f, 0.2f, 0.15f), new Vector3(-0.28f, 0.48f, 0.6f));
        int childrenAfterReplay = CountDescendants(effectA.transform);
        Check(childrenAfterReplay == childrenAfterStart, "replay child accumulation", ref failures, details);

        effectA.Stop();
        Check(!effectA.IsPlaying, "A Stop", ref failures, details);
        Check(CountDescendants(effectA.transform) == childrenAfterReplay, "Stop child stability", ref failures, details);

        effectA.PlaySegment(1, new Vector3(-0.28f, 0.48f, 0.6f), new Vector3(0.02f, -0.06f, 0.74f));
        Check(effectA.IsSegmentPlaying(1), "A reuse", ref failures, details);

        effectA.StopSegment(1);
        Check(!effectA.IsSegmentPlaying(1), "A StopSegment", ref failures, details);

        effectA.PlaySegment(0, new Vector3(-0.9f, 0.2f, 0.15f), new Vector3(-0.28f, 0.48f, 0.6f));
        Advance(effectA, effectA.SegmentDuration + 0.04f, 0.02f);
        Check(!effectA.IsPlaying, "natural completion", ref failures, details);
        Check(CountDescendants(effectA.transform) == childrenAfterReplay, "natural child stability", ref failures, details);

        effectA.PlaySegment(2, new Vector3(0.02f, -0.06f, 0.74f), new Vector3(0.45f, 0.48f, 0.42f));
        effectB.PlaySegment(
            0,
            new Vector3(0.45f, 4.48f, 0.42f),
            new Vector3(0.7f, 3.86f, 0.02f)
        );
        effectA.Advance(0.02f);
        effectB.Advance(0.02f);
        Check(effectA.IsPlaying && effectB.IsPlaying, "simultaneous instances", ref failures, details);

        effectA.Stop();
        effectB.Advance(0.02f);
        Check(!effectA.IsPlaying && effectB.IsSegmentPlaying(0), "instance independence", ref failures, details);

        effectB.Stop();
        Check(!effectB.IsPlaying, "B Stop", ref failures, details);
        Check(
            (effectA.transform.position - startPosition).sqrMagnitude < 0.000001f &&
            (effectA.transform.localScale - startScale).sqrMagnitude < 0.000001f,
            "caller transform ownership",
            ref failures,
            details
        );

        if (failures == 0)
        {
            Debug.Log(
                "[E12ProductionValidation] PASS failures=0 childrenA=" +
                CountDescendants(effectA.transform) +
                " childrenB=" +
                CountDescendants(effectB.transform),
                this
            );
        }
        else
        {
            Debug.LogError(
                "[E12ProductionValidation] FAIL failures=" + failures + " " + details,
                this
            );
        }

        if (previewWasEnabled)
            previewController.enabled = true;
        running = false;
    }

    static void Advance(ChainLightningEffect effect, float totalTime, float step)
    {
        int steps = Mathf.CeilToInt(totalTime / step);
        for (int i = 0; i < steps; i++)
            effect.Advance(step);
    }

    static void Check(bool condition, string label, ref int failures, StringBuilder details)
    {
        if (condition)
            return;

        failures++;
        if (details.Length > 0)
            details.Append(';');
        details.Append(label);
    }

    static int CountDescendants(Transform root)
    {
        if (root == null)
            return 0;

        int count = 0;
        for (int i = 0; i < root.childCount; i++)
            count += 1 + CountDescendants(root.GetChild(i));
        return count;
    }
}
