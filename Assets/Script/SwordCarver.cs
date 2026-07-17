using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剣で壁の表面に輪郭を「描き」、辺が閉じた 1 本のループになったら
/// カメラ前方へ貫通する穴をくり抜く。
///
/// 操作モデル:
///   - 1 スワイプ ＝ OnTriggerEnter（侵入点）→ OnTriggerExit（離脱点）で 1 本の辺。
///   - 端点は weldDistance 以内なら既存頂点に溶接し、頂点グラフ（verts / edges）を作る。
///   - 全頂点が次数 2 で全辺が 1 サイクルを成したら「閉じた 1 本ループ」と判定 →
///     WallCarver でカメラ前方（punchCamera.forward）へ貫通くり抜き。
///     （始点に厳密に戻る必要はなく、どの頂点で閉じても検出される。）
///
/// 自己交差チェック:
///   3 辺目以降、新しい辺を加える前に、頂点を共有しない既存辺との交差を検証する。
///   交差していたら（単純多角形にならないので）その辺を無視する。
///   交差判定は「辺の面内法線との内積の符号」で両端の表裏を見る straddle 法。
///
/// 交点（頂点）の求め方:
///   トリガーは接触点を返さないため、bladeTip からカメラ前方へ Collider.Raycast して
///   壁“前面”との交点を採用する（貫通方向とそろうので穴の前面位置と一致する）。
///
/// セットアップ / 制限は従来どおり（凸の輪郭・完全貫通・Read/Write ON）。
/// </summary>
public class SwordCarver : MonoBehaviour
{
    [Header("参照")]
    [Tooltip("交点サンプルに使う刃先。未指定ならこの Transform。")]
    public Transform bladeTip;

    [Tooltip("貫通方向に使うカメラ。未指定なら Camera.main。")]
    public Camera punchCamera;

    [Tooltip("断面（穴の内壁）に割り当てるマテリアル（任意）。")]
    public Material capMaterial;

    [Header("対象")]
    [Tooltip("このタグの壁だけを対象にする。")]
    public string wallTag = "Cavable";

    [Header("輪郭設定")]
    [Tooltip("頂点を同一視・ループ閉合判定に使う距離（ワールド, m）。")]
    public float weldDistance = 0.05f;

    [Tooltip("輪郭の最大辺数（暴走防止）。これを超えたら破棄してやり直し。")]
    public int maxEdges = 12;

    [Tooltip("前面 Raycast の開始を刃先から手前へずらす距離(m)と探索長。")]
    public float rayMargin = 0.5f;

    // 描画中の対象壁。
    GameObject activeWall;

    // 輪郭の頂点（ワールド・溶接済み）と、頂点インデックスで表した辺。
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<(int a, int b)> edges = new List<(int a, int b)>();

    // 交差判定に使う壁前面の法線（最後にサンプルした hit.normal）。
    Vector3 faceNormal = Vector3.up;

    // 現在のスワイプの侵入点。
    bool hasEntry;
    Vector3 entryPoint;

    Transform Tip => bladeTip != null ? bladeTip : transform;
    Camera Cam => punchCamera != null ? punchCamera : Camera.main;

    void OnTriggerEnter(Collider other)
    {
        if (!IsWall(other)) return;

        // 別の壁に乗り換えたら描きかけをリセット。
        if (activeWall != null && other.gameObject != activeWall) ResetOutline();
        activeWall = other.gameObject;

        if (TrySampleHit(other, out Vector3 p))
        {
            entryPoint = p;
            hasEntry = true;
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (activeWall == null || other.gameObject != activeWall || !hasEntry) return;
        hasEntry = false;

        if (!TrySampleHit(other, out Vector3 exitPoint)) return;

        AddSwipe(entryPoint, exitPoint);
    }

    /// <summary>1 スワイプ（侵入点→離脱点）を辺として取り込み、閉じたらくり抜く。</summary>
    void AddSwipe(Vector3 entry, Vector3 exit)
    {
        // 追加した頂点を巻き戻せるよう、追加前の数を控える。
        int beforeCount = verts.Count;
        int ia = WeldVertex(entry);
        int ib = WeldVertex(exit);

        // 退化（同一点に溶接）/ 既存と重複 / 既存の非隣接辺と交差 なら不採用。
        bool reject = ia == ib
                      || EdgeExists(ia, ib)
                      || (edges.Count >= 2 && IntersectsExisting(ia, ib));
        if (reject)
        {
            verts.RemoveRange(beforeCount, verts.Count - beforeCount); // 追加分を巻き戻し
            if (ia != ib) Debug.LogWarning("[SwordCarver] 辺が重複/交差したため無視しました。");
            return;
        }

        edges.Add((ia, ib));

        if (TryGetClosedLoop(out List<int> ordered))
        {
            CarveHole(ordered);
            return;
        }

        if (edges.Count > maxEdges)
        {
            Debug.LogWarning("[SwordCarver] 辺数が上限を超えたため輪郭を破棄しました。");
            ResetOutline();
        }
    }

    /// <summary>p を既存頂点に溶接（weldDistance 以内）。無ければ新規追加してインデックスを返す。</summary>
    int WeldVertex(Vector3 p)
    {
        float sqr = weldDistance * weldDistance;
        for (int i = 0; i < verts.Count; i++)
            if ((verts[i] - p).sqrMagnitude <= sqr) return i;
        verts.Add(p);
        return verts.Count - 1;
    }

    bool EdgeExists(int a, int b)
    {
        foreach (var e in edges)
            if ((e.a == a && e.b == b) || (e.a == b && e.b == a)) return true;
        return false;
    }

    /// <summary>新辺 (ia,ib) が、頂点を共有しない既存辺と交差するか。</summary>
    bool IntersectsExisting(int ia, int ib)
    {
        Vector3 A = verts[ia], B = verts[ib];
        foreach (var e in edges)
        {
            if (e.a == ia || e.a == ib || e.b == ia || e.b == ib) continue; // 隣接辺は除外
            if (SegmentsCross(A, B, verts[e.a], verts[e.b])) return true;
        }
        return false;
    }

    /// <summary>
    /// 壁前面（faceNormal）上の 2 線分 AB / CD が交差するか。
    /// 各辺の面内法線（辺×faceNormal）と相手 2 点の内積の積が負＝相手が辺の両側にある。
    /// 両方の辺でそれが成り立てば交差。
    /// </summary>
    bool SegmentsCross(Vector3 A, Vector3 B, Vector3 C, Vector3 D)
    {
        Vector3 n1 = Vector3.Cross(B - A, faceNormal); // AB の面内法線
        Vector3 n2 = Vector3.Cross(D - C, faceNormal); // CD の面内法線
        float s1 = Vector3.Dot(n1, C - A) * Vector3.Dot(n1, D - A); // C,D が AB の両側か
        float s2 = Vector3.Dot(n2, A - C) * Vector3.Dot(n2, B - C); // A,B が CD の両側か
        return s1 < 0f && s2 < 0f;
    }

    /// <summary>
    /// 現在の辺集合が「閉じた 1 本ループ」なら true。順序付き頂点列を ordered に返す。
    /// 条件: 全使用頂点の次数が 2、頂点数 = 辺数、1 サイクルで全辺を巡れて始点に戻る。
    /// </summary>
    bool TryGetClosedLoop(out List<int> ordered)
    {
        ordered = null;
        int e = edges.Count;
        if (e < 3) return false;

        // 頂点ごとの接続辺リスト。
        var inc = new Dictionary<int, List<int>>();
        void AddInc(int v, int ei)
        {
            if (!inc.TryGetValue(v, out var list)) { list = new List<int>(); inc[v] = list; }
            list.Add(ei);
        }
        for (int i = 0; i < e; i++) { AddInc(edges[i].a, i); AddInc(edges[i].b, i); }

        // 全頂点が次数 2、かつ 頂点数 == 辺数（＝単一サイクルの必要条件）。
        if (inc.Count != e) return false;
        foreach (var kv in inc)
            if (kv.Value.Count != 2) return false;

        // 1 サイクルを辿る。全辺を使い切って始点に戻れば閉じた 1 本ループ。
        var used = new bool[e];
        var path = new List<int>(e);
        int startV = edges[0].a;
        int curV = startV;
        for (int step = 0; step < e; step++)
        {
            path.Add(curV);
            int nextE = -1;
            foreach (int ei in inc[curV])
                if (!used[ei]) { nextE = ei; break; }
            if (nextE < 0) return false;
            used[nextE] = true;
            var ed = edges[nextE];
            curV = ed.a == curV ? ed.b : ed.a;
        }
        if (curV != startV) return false; // 途中で枝分かれ等

        ordered = path;
        return true;
    }

    void CarveHole(List<int> ordered)
    {
        Camera cam = Cam;
        if (cam == null || activeWall == null) { ResetOutline(); return; }

        var loopWorld = new List<Vector3>(ordered.Count);
        foreach (int idx in ordered) loopWorld.Add(verts[idx]);

        GameObject holed = WallCarver.Carve(activeWall, loopWorld, cam.transform.forward, capMaterial);
        if (holed == null)
            Debug.LogWarning("[SwordCarver] くり抜きに失敗しました（凸でない／壁を囲っていない等）。");

        ResetOutline();
    }

    /// <summary>bladeTip からカメラ前方へ Raycast し、壁前面との交点を得る。</summary>
    bool TrySampleHit(Collider wall, out Vector3 point)
    {
        point = default;
        Camera cam = Cam;
        if (cam == null) return false;

        Vector3 d = cam.transform.forward;
        Vector3 origin = Tip.position - d * rayMargin;
        float maxDist = rayMargin * 2f + wall.bounds.size.magnitude;

        if (wall.Raycast(new Ray(origin, d), out RaycastHit hit, maxDist))
        {
            point = hit.point;
            faceNormal = hit.normal; // 交差判定に使う前面法線を更新
            return true;
        }
        // フォールバック: 刃先に最も近い表面点。
        point = wall.ClosestPoint(Tip.position);
        return true;
    }

    void ResetOutline()
    {
        verts.Clear();
        edges.Clear();
        hasEntry = false;
        activeWall = null;
    }

    bool IsWall(Collider other)
        => string.IsNullOrEmpty(wallTag) || other.CompareTag(wallTag);

    // Scene ビューで描きかけの輪郭（辺と頂点）を可視化。
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        foreach (var e in edges)
            Gizmos.DrawLine(verts[e.a], verts[e.b]);
        Gizmos.color = Color.yellow;
        foreach (var v in verts)
            Gizmos.DrawSphere(v, 0.02f);
    }
}
