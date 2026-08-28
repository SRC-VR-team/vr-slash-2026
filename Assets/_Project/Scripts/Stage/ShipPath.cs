using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 制御点（Waypoint）から曲線を焼いて ShipPathRegistry に登録する（#33）。
///
/// ★曲線は Stage 側の関心事。Player 側（ShipMover #40）には細かい Pose[] だけを渡す。
///   ShipMover は「点列を累積距離で辿る」だけなので、直線でも曲線でもコードが変わらない。
///
/// ★Points はワールド座標を焼き付ける。
///   だからチャンクの位置が確定してから Awake を走らせる必要がある。
///   （チャンク Prefab のルートは非アクティブで保存し、生成 → AssignStageId → SetActive の順に呼ぶ・#60）
/// </summary>
public sealed class ShipPath : MonoBehaviour
{
    [Header("どのステージの経路か（生成時に StageChunk が配る）")]
    [SerializeField]
    private int _stageId = 1;

    [Header("走破時間（秒）。船はこの時間で走り切る")]
    [SerializeField]
    private float _duration = 60f;

    [Header("曲線を焼く刻み（m）。細かいほど滑らかで、要素数が増える")]
    [SerializeField]
    private float _sampleSpacing = 0.5f;

    [Header("制御点。未設定なら子の Waypoint を上から順に使う")]
    [SerializeField]
    private Waypoint[] _controlPoints;

    private bool _registered;

    /// <summary>#60 の Streamer が SetActive の直前に呼ぶ。Inspector では設定しない。</summary>
    public void AssignStageId(int stageId)
    {
        _stageId = stageId;
    }

    private void Awake()
    {
        Pose[] baked = Bake();
        if (baked == null)
        {
            Debug.LogWarning(
                $"[ShipPath] {name} の制御点が2つ未満です。経路を登録しません。",
                this
            );
            return;
        }

        ShipPathRegistry.Register(_stageId, new ShipPathSegment(baked, _duration));
        _registered = true;
    }

    private void OnDestroy()
    {
        if (_registered)
        {
            ShipPathRegistry.Unregister(_stageId);
        }
    }

    /// <summary>制御点のワールド座標を集める。Inspector 未設定なら子から拾う。</summary>
    private List<Vector3> GatherPositions()
    {
        var result = new List<Vector3>();

        if (_controlPoints != null && _controlPoints.Length > 0)
        {
            foreach (Waypoint w in _controlPoints)
            {
                if (w != null)
                {
                    result.Add(w.transform.position);
                }
            }

            return result;
        }

        foreach (Waypoint w in GetComponentsInChildren<Waypoint>(true))
        {
            result.Add(w.transform.position);
        }

        return result;
    }

    /// <summary>
    /// Catmull-Rom を _sampleSpacing 刻みで焼いて Pose[] にする。
    /// 回転は次の点への方向から作り、fwd.y = 0 で水平に保つ（船が前後に傾かないように）。
    /// </summary>
    private Pose[] Bake()
    {
        List<Vector3> cp = GatherPositions();
        if (cp.Count < 2)
        {
            return null;
        }

        var points = new List<Vector3>();

        for (int i = 0; i < cp.Count - 1; i++)
        {
            // 端の区間は P0 / P3 が無いので、端点を複製して補う。
            Vector3 p0 = cp[Mathf.Max(i - 1, 0)];
            Vector3 p1 = cp[i];
            Vector3 p2 = cp[i + 1];
            Vector3 p3 = cp[Mathf.Min(i + 2, cp.Count - 1)];

            // 弦の長さを基準に分割数を決める。曲がっている区間は自然に密になる。
            float chord = Vector3.Distance(p1, p2);
            int steps = Mathf.Max(1, Mathf.CeilToInt(chord / Mathf.Max(_sampleSpacing, 0.01f)));

            // 区間の終点は次の区間の始点なので含めない（重複を避ける）。
            for (int s = 0; s < steps; s++)
            {
                points.Add(CatmullRom(p0, p1, p2, p3, (float)s / steps));
            }
        }

        points.Add(cp[cp.Count - 1]);

        var poses = new Pose[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 fwd =
                i < points.Count - 1 ? points[i + 1] - points[i] : points[i] - points[i - 1];
            fwd.y = 0f; // ★水平に保つ

            Quaternion rot =
                fwd.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(fwd) : Quaternion.identity;
            poses[i] = new Pose(points[i], rot);
        }

        return poses;
    }

    /// <summary>
    /// Catmull-Rom スプライン。<b>制御点を必ず通る</b>のが Bezier との違い。
    /// P0 と P3 は接線を決めるためだけに使い、返すのは P1〜P2 の区間の点。
    /// </summary>
    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;

        return 0.5f
            * (
                (2f * p1)
                + (-p0 + p2) * t
                + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                + (-p0 + 3f * p1 - 3f * p2 + p3) * t3
            );
    }

    // ★焼いた曲線を必ず描く。制御点だけ見ても実際の軌道は分からない。
    private void OnDrawGizmos()
    {
        Pose[] baked = Bake();
        if (baked == null)
        {
            return;
        }

        Gizmos.color = Color.green;
        for (int i = 0; i < baked.Length - 1; i++)
        {
            Gizmos.DrawLine(baked[i].position, baked[i + 1].position);
        }

        // 始点と終点を区別できるように
        Gizmos.color = Color.white;
        Gizmos.DrawWireSphere(baked[0].position, 0.3f);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(baked[baked.Length - 1].position, 0.3f);
    }
}
