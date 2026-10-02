using System.Collections.Generic;
using UnityEngine;

/// <summary>録画の区切り方。</summary>
public enum RecordingSegmentKind
{
    /// <summary>右トリガーを押している区間（ため斬撃など）。</summary>
    TriggerHold,

    /// <summary>手の速さがしきい値を超えている区間（通常の振り）。トリガーの有無は問わない。</summary>
    Swing,
}

/// <summary>録画の中の1区間。サンプル番号は終端を含まない [Start, End)。</summary>
public readonly struct RecordingSegment
{
    public RecordingSegment(RecordingSegmentKind kind, int index, int startSample, int endSample)
    {
        Kind = kind;
        Index = index;
        StartSample = startSample;
        EndSample = endSample;
    }

    public RecordingSegmentKind Kind { get; }

    /// <summary>同じ種類の中での0始まりの番号。</summary>
    public int Index { get; }

    public int StartSample { get; }
    public int EndSample { get; }

    public string Label => $"{Kind}#{Index + 1}";

    public override string ToString() => $"{Label}[{StartSample}-{EndSample})";
}

/// <summary>
/// 【Sandbox 専用】録画をシーケンスに区切る。結果は録画とパラメーターだけで決まり、
/// 実行のたびに変わらない（自動テストで区間番号を固定の名前として使うため）。
/// </summary>
public static class ControllerRecordingSegments
{
    /// <summary>右トリガーの押下区間。短いチャタリング（mergeGap 以下の離し）は1区間にまとめる。</summary>
    public static List<RecordingSegment> TriggerHolds(
        ControllerRecording recording,
        int mergeGapSamples = 3,
        int minSamples = 3
    )
    {
        var flags = new bool[recording.samples.Count];
        for (int i = 0; i < flags.Length; i++)
            flags[i] = recording.samples[i].rightTriggerHeld;
        return ToSegments(RecordingSegmentKind.TriggerHold, flags, mergeGapSamples, minSamples);
    }

    /// <summary>
    /// 手の速さが speedThreshold (m/s) を超える区間。剣の当たり判定（刃先速度）とは別物で、
    /// あくまで「振りっぽい所を頭出しする」ための目安。
    /// </summary>
    public static List<RecordingSegment> Swings(
        ControllerRecording recording,
        float speedThreshold = 1.5f,
        float mergeGapSeconds = 0.3f,
        int minSamples = 4
    )
    {
        int count = recording.samples.Count;
        var flags = new bool[count];
        float rate = Mathf.Max(1, recording.sampleRateHz);
        for (int i = 1; i < count; i++)
        {
            float speed =
                Vector3.Distance(
                    recording.samples[i].rightPosition,
                    recording.samples[i - 1].rightPosition
                ) * rate;
            flags[i] = speed > speedThreshold;
        }

        int mergeGap = Mathf.RoundToInt(mergeGapSeconds * rate);
        return ToSegments(RecordingSegmentKind.Swing, flags, mergeGap, minSamples);
    }

    private static List<RecordingSegment> ToSegments(
        RecordingSegmentKind kind,
        bool[] flags,
        int mergeGapSamples,
        int minSamples
    )
    {
        var ranges = new List<Vector2Int>();
        int start = -1;
        for (int i = 0; i <= flags.Length; i++)
        {
            bool on = i < flags.Length && flags[i];
            if (on && start < 0)
            {
                start = i;
            }
            else if (!on && start >= 0)
            {
                if (ranges.Count > 0 && start - ranges[ranges.Count - 1].y < mergeGapSamples)
                    ranges[ranges.Count - 1] = new Vector2Int(ranges[ranges.Count - 1].x, i);
                else
                    ranges.Add(new Vector2Int(start, i));
                start = -1;
            }
        }

        var segments = new List<RecordingSegment>();
        foreach (Vector2Int range in ranges)
        {
            if (range.y - range.x >= minSamples)
                segments.Add(new RecordingSegment(kind, segments.Count, range.x, range.y));
        }

        return segments;
    }
}
