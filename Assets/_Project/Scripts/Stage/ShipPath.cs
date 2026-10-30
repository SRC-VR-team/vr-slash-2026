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
///
/// ★曲線は centripetal Catmull-Rom（2026-10-30 に uniform から変更）。
///   uniform は制御点の間隔を見ずに接線を決めるので、短い区間の隣に長い区間があると
///   （LimA: 6m → 14m → 84m、ゴール手前: 128m → 21m）短い区間で曲線が行き過ぎて焼いた点が密集し、
///   数 cm の横ずれが向きの急変になって、見た目は真っすぐなのに船が首を振っていた。
///   centripetal は間隔に応じて接線を抑えるので、制御点をどう置いても行き過ぎない。
/// </summary>
public sealed class ShipPath : MonoBehaviour
{
    /// <summary>Catmull-Rom の種類。0 = uniform、0.5 = centripetal、1 = chordal。</summary>
    private const float Alpha = 0.5f;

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
            Vector3 p1 = cp[i];
            Vector3 p2 = cp[i + 1];

            // 端の区間は P0 / P3 が無いので、隣の点を反対側へ折り返して補う。
            // ★端点の複製だと centripetal の knot 間隔が 0 になり、割り算が壊れる。
            Vector3 p0 = i > 0 ? cp[i - 1] : 2f * p1 - p2;
            Vector3 p3 = i + 2 < cp.Count ? cp[i + 2] : 2f * p2 - p1;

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
    /// centripetal Catmull-Rom スプライン（Barry-Goldman の求め方）。<b>制御点を必ず通る</b>のが Bezier との違い。
    /// P0 と P3 は接線を決めるためだけに使い、返すのは P1〜P2 の区間の点（u = 0 で P1、u = 1 で P2）。
    /// 各点の間隔を「距離の Alpha 乗」で測るので、間隔が不揃いでも行き過ぎやループが起きない。
    /// </summary>
    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
    {
        float t0 = 0f;
        float t1 = t0 + KnotInterval(p0, p1);
        float t2 = t1 + KnotInterval(p1, p2);
        float t3 = t2 + KnotInterval(p2, p3);
        float t = Mathf.Lerp(t1, t2, u);

        Vector3 a1 = Blend(p0, p1, t0, t1, t);
        Vector3 a2 = Blend(p1, p2, t1, t2, t);
        Vector3 a3 = Blend(p2, p3, t2, t3, t);
        Vector3 b1 = Blend(a1, a2, t0, t2, t);
        Vector3 b2 = Blend(a2, a3, t1, t3, t);
        return Blend(b1, b2, t1, t2, t);
    }

    /// <summary>
    /// 隣り合う制御点の knot 間隔。★同じ位置に置かれた制御点でも 0 割りにならないよう下限を付ける。
    /// </summary>
    private static float KnotInterval(Vector3 a, Vector3 b)
    {
        return Mathf.Max(Mathf.Pow(Vector3.Distance(a, b), Alpha), 1e-4f);
    }

    /// <summary>knot が ta のとき a、tb のとき b になる線形補間（範囲外は外挿）。</summary>
    private static Vector3 Blend(Vector3 a, Vector3 b, float ta, float tb, float t)
    {
        return (tb - t) / (tb - ta) * a + (t - ta) / (tb - ta) * b;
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
