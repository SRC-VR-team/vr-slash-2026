using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// メッシュを 1 枚の平面で 2 分割し、元の GameObject から 2 つの GameObject を生成するユーティリティ。
/// 元の GameObject は削除する。
///
/// 性能方針:
///   Mesh.vertices / normals / uv / triangles は冒頭で一度だけ配列に取り出してキャッシュし、
///   以降の処理ではその配列のみを参照する（プロパティアクセスを繰り返さない）。
///
/// 断面（切断面）方針:
///   重心ファンではなく耳刈り法（Ear Clipping）で三角形化する。
///   中空形状（チューブ等）では断面が「外周ループ + 穴ループ」になるため、
///   閉ループを複数検出 → 包含関係で外周/穴を判定 → 穴を外周にブリッジ結合してから耳刈りする。
///
/// 前提:
///   - target に MeshFilter と MeshRenderer が付いていること。
///   - Mesh の Read/Write Enabled が ON（ランタイムで頂点を読むため）。
/// </summary>
public static class MeshCut
{
    // 断面の頂点を同一視（溶接）するための量子化グリッド幅（ローカル空間）。
    const float WeldEpsilon = 1e-4f;

    /// <summary>
    /// target を plane（ワールド座標系）で 2 分割する。
    /// 成功時は [0]=plane.normal 側 / [1]=反対側 の 2 つの GameObject を返し、元は削除する。
    /// 平面がメッシュを横切らない場合は何もせず null を返す。
    /// </summary>
    /// <param name="capMaterial">断面に割り当てるマテリアル。null の場合は断面をサブメッシュ 0 に含める。</param>
    /// <param name="splitComponents">
    /// true（既定）: 各側を「つながっている塊」ごとに別の GameObject にする。
    /// false: 各側を 1 つの GameObject にまとめる（必ず 2 つ）。★部品が分かれたモデルを
    /// まとめて焼いたメッシュで true にすると、部品の数だけ破片が飛び散る。
    /// </param>
    public static GameObject[] Cut(
        GameObject target,
        Plane plane,
        Material capMaterial = null,
        bool splitComponents = true)
    {
        if (target == null) return null;

        var filter = target.GetComponent<MeshFilter>();
        var renderer = target.GetComponent<MeshRenderer>();
        if (filter == null || filter.sharedMesh == null)
        {
            Debug.LogWarning("[MeshCut] MeshFilter / sharedMesh が見つかりません。");
            return null;
        }

        Mesh mesh = filter.sharedMesh;
        if (!mesh.isReadable)
        {
            Debug.LogWarning("[MeshCut] Mesh の Read/Write Enabled が OFF です。インポート設定で ON にしてください。");
            return null;
        }

        // ---- 平面をローカル空間へ変換 ----------------------------------------
        // 点はそのまま、法線は (localToWorld)^T を掛けると world->local へ正しく変換できる（非一様スケール対応）。
        Vector3 worldPoint = plane.normal * -plane.distance;
        Vector3 localPoint = target.transform.InverseTransformPoint(worldPoint);
        Vector3 localNormal = target.transform.localToWorldMatrix.transpose.MultiplyVector(plane.normal).normalized;

        if (!BuildHalves(mesh, localNormal, localPoint, capMaterial, out var pos, out var neg))
            return null; // この瞬間は平面が当たっていないだけ。次フレームで再挑戦。

        // ---- 2 つの GameObject を生成 ---------------------------------------
        int subMeshCount = mesh.subMeshCount;
        bool separateCap = capMaterial != null;
        int outSubMeshCount = subMeshCount + (separateCap ? 1 : 0);
        int capSub = separateCap ? subMeshCount : 0;

        Material[] srcMats = renderer != null ? renderer.sharedMaterials : new Material[0];
        Material[] outMats = new Material[outSubMeshCount];
        for (int i = 0; i < subMeshCount; i++)
            outMats[i] = i < srcMats.Length ? srcMats[i] : null;
        if (separateCap) outMats[capSub] = capMaterial;

        // ---- 連結成分ごとに GameObject 化 -----------------------------------
        // 表/裏それぞれを「つながっている塊」に分解する。H 型などで片側が複数に
        // 分かれている場合も、塊の数だけオブジェクトが生成される。
        var pieces = new List<GameObject>();
        int index = 0;
        if (splitComponents)
        {
            foreach (var m in pos.SplitIntoComponents())
                pieces.Add(CreatePiece(target, $"{target.name}_Piece{index++}", m, outMats));
            foreach (var m in neg.SplitIntoComponents())
                pieces.Add(CreatePiece(target, $"{target.name}_Piece{index++}", m, outMats));
        }
        else
        {
            pieces.Add(CreatePiece(target, $"{target.name}_Piece0", pos.ToSingleMesh(), outMats));
            pieces.Add(CreatePiece(target, $"{target.name}_Piece1", neg.ToSingleMesh(), outMats));
        }

        // ---- 元を削除 -------------------------------------------------------
        if (Application.isPlaying) Object.Destroy(target);
        else Object.DestroyImmediate(target);

        return pieces.ToArray();
    }

    /// <summary>
    /// ローカル平面でメッシュを 2 分割し、連結成分分解や GameObject 化を行わずに
    /// 単一メッシュ 2 つ（posMesh=localNormal 側 / negMesh=反対側）で返す。
    /// 穴くり抜き等で「メモリ上で繰り返しカットする」用途の軽量入口。
    /// 平面が横切らない場合は false。
    /// </summary>
    public static bool SliceLocal(Mesh mesh, Vector3 localNormal, Vector3 localPoint,
                                  Material capMaterial, out Mesh posMesh, out Mesh negMesh)
    {
        posMesh = null; negMesh = null;
        if (mesh == null) return false;
        if (!mesh.isReadable)
        {
            Debug.LogWarning("[MeshCut] Mesh の Read/Write Enabled が OFF です。");
            return false;
        }
        if (!BuildHalves(mesh, localNormal, localPoint, capMaterial, out var pos, out var neg))
            return false;
        posMesh = pos.ToSingleMesh();
        negMesh = neg.ToSingleMesh();
        return true;
    }

    /// <summary>
    /// メッシュをローカル平面で 2 分割し、断面（cap）まで作った状態の
    /// 表(localNormal 側)/裏 MeshBuilder を返す。GameObject 化・連結成分分解は
    /// 呼び出し側に委ねる。平面が横切らない場合は false。
    /// </summary>
    static bool BuildHalves(Mesh mesh, Vector3 localNormal, Vector3 localPoint,
                            Material capMaterial, out MeshBuilder pos, out MeshBuilder neg)
    {
        pos = null; neg = null;

        // ---- メッシュデータを一度だけキャッシュ（性能要件）-------------------
        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        Vector2[] uvs = mesh.uv;
        int vertexCount = vertices.Length;
        bool hasNormals = normals != null && normals.Length == vertexCount;
        bool hasUVs = uvs != null && uvs.Length == vertexCount;
        int subMeshCount = mesh.subMeshCount;

        // 各頂点の符号付き距離を一度だけ計算しておく。
        float[] dist = new float[vertexCount];
        for (int i = 0; i < vertexCount; i++)
            dist[i] = Vector3.Dot(localNormal, vertices[i] - localPoint);

        bool separateCap = capMaterial != null;
        int outSubMeshCount = subMeshCount + (separateCap ? 1 : 0);
        int capSub = separateCap ? subMeshCount : 0;

        // posB = localNormal 側（d >= 0）, negB = 反対側
        var posB = new MeshBuilder(vertices, normals, uvs, hasNormals, hasUVs, outSubMeshCount);
        var negB = new MeshBuilder(vertices, normals, uvs, hasNormals, hasUVs, outSubMeshCount);

        // ---- 断面の境界頂点（溶接済み）と切断セグメント -----------------------
        var capPositions = new List<Vector3>();
        var weldMap = new Dictionary<(int, int, int), int>();
        var capSegments = new List<(int a, int b)>();

        int WeldCap(Vector3 p)
        {
            var key = (Mathf.RoundToInt(p.x / WeldEpsilon),
                       Mathf.RoundToInt(p.y / WeldEpsilon),
                       Mathf.RoundToInt(p.z / WeldEpsilon));
            if (weldMap.TryGetValue(key, out int idx)) return idx;
            idx = capPositions.Count;
            capPositions.Add(p);
            weldMap[key] = idx;
            return idx;
        }

        void Fan(MeshBuilder b, int sub, List<int> poly)
        {
            for (int i = 2; i < poly.Count; i++)
                b.AddTri(sub, poly[0], poly[i - 1], poly[i]);
        }

        // ---- 三角形ごとに分割 -------------------------------------------------
        var posPoly = new List<int>(4);
        var negPoly = new List<int>(4);

        for (int sub = 0; sub < subMeshCount; sub++)
        {
            int[] tris = mesh.GetTriangles(sub); // サブメッシュ単位で一度だけ取得
            for (int t = 0; t < tris.Length; t += 3)
            {
                int o0 = tris[t], o1 = tris[t + 1], o2 = tris[t + 2];
                int[] tri = { o0, o1, o2 };

                posPoly.Clear();
                negPoly.Clear();
                int capA = -1, capB = -1;

                // 頂点を巡回しつつ、辺が平面をまたぐ箇所に交点頂点を挿入。
                // これで両側のポリゴンが元の巻き順を保ったまま得られる。
                for (int k = 0; k < 3; k++)
                {
                    int cur = tri[k];
                    int nxt = tri[(k + 1) % 3];
                    float dc = dist[cur];
                    float dn = dist[nxt];

                    if (dc >= 0f) posPoly.Add(posB.AddOriginal(cur));
                    else negPoly.Add(negB.AddOriginal(cur));

                    bool crosses = (dc >= 0f) != (dn >= 0f);
                    if (crosses)
                    {
                        float s = dc / (dc - dn); // 交点までの補間係数
                        Vector3 p = Vector3.LerpUnclamped(vertices[cur], vertices[nxt], s);
                        Vector3 n = hasNormals ? Vector3.LerpUnclamped(normals[cur], normals[nxt], s).normalized : default;
                        Vector2 uv = hasUVs ? Vector2.LerpUnclamped(uvs[cur], uvs[nxt], s) : default;

                        posPoly.Add(posB.AddNew(p, n, uv));
                        negPoly.Add(negB.AddNew(p, n, uv));

                        int weld = WeldCap(p);
                        if (capA < 0) capA = weld; else capB = weld;
                    }
                }

                Fan(posB, sub, posPoly);
                Fan(negB, sub, negPoly);

                if (capA >= 0 && capB >= 0 && capA != capB)
                    capSegments.Add((capA, capB));
            }
        }

        // 平面がメッシュを横切らなかった（実際には切れていない）場合は中止。
        if (posB.TriangleCount == 0 || negB.TriangleCount == 0)
            return false;

        // ---- 断面（cap）の生成 ----------------------------------------------
        if (capSegments.Count > 0)
        {
            BuildCap(capSegments, capPositions, localNormal, localPoint,
                     posB, negB, capSub, hasNormals, hasUVs);
        }

        pos = posB; neg = negB;
        return true;
    }

    static GameObject CreatePiece(GameObject source, string name, Mesh mesh, Material[] materials)
    {
        var go = new GameObject(name);
        var srcTf = source.transform;
        go.transform.SetParent(srcTf.parent, false);
        go.transform.SetPositionAndRotation(srcTf.position, srcTf.rotation);
        go.transform.localScale = srcTf.localScale;

        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        // 物理が必要なら呼び出し側で Rigidbody / MeshCollider を追加する。
        return go;
    }

    // =====================================================================
    //  断面生成: ループ抽出 → 外周/穴判定 → 穴ブリッジ → 耳刈り
    // =====================================================================
    static void BuildCap(List<(int a, int b)> segments, List<Vector3> capPositions,
                         Vector3 localNormal, Vector3 localPoint,
                         MeshBuilder pos, MeshBuilder neg, int capSub,
                         bool hasNormals, bool hasUVs)
    {
        // 断面平面上の 2D 基底 (u, v) を作る。u × v = localNormal となるようにする。
        Vector3 w = localNormal;
        Vector3 helper = Mathf.Abs(w.y) < 0.99f ? Vector3.up : Vector3.right;
        Vector3 u = Vector3.Normalize(Vector3.Cross(w, helper));
        Vector3 v = Vector3.Cross(w, u);

        int capCount = capPositions.Count;
        var pts = new Vector2[capCount];
        for (int i = 0; i < capCount; i++)
        {
            Vector3 rel = capPositions[i] - localPoint;
            pts[i] = new Vector2(Vector3.Dot(rel, u), Vector3.Dot(rel, v));
        }

        List<List<int>> loops = BuildLoops(segments);
        if (loops.Count == 0) return;

        // 各ループの包含深さと最も内側の親を求める。
        int L = loops.Count;
        float[] area = new float[L];
        for (int i = 0; i < L; i++) area[i] = Mathf.Abs(SignedArea(loops[i], pts));

        int[] depth = new int[L];
        int[] parent = new int[L];
        for (int i = 0; i < L; i++)
        {
            parent[i] = -1;
            Vector2 rep = pts[loops[i][0]];
            for (int j = 0; j < L; j++)
            {
                if (j == i) continue;
                if (PointInPolygon(rep, loops[j], pts))
                {
                    depth[i]++;
                    if (parent[i] == -1 || area[j] < area[parent[i]]) parent[i] = j;
                }
            }
        }

        // pos 側の cap 法線は -w、neg 側は +w（それぞれ固体から外向き）。
        var negCapMap = new Dictionary<int, int>();
        var posCapMap = new Dictionary<int, int>();

        int NegCap(int ci)
        {
            if (negCapMap.TryGetValue(ci, out int idx)) return idx;
            idx = neg.AddNew(capPositions[ci], w, pts[ci]);
            negCapMap[ci] = idx;
            return idx;
        }
        int PosCap(int ci)
        {
            if (posCapMap.TryGetValue(ci, out int idx)) return idx;
            idx = pos.AddNew(capPositions[ci], -w, pts[ci]);
            posCapMap[ci] = idx;
            return idx;
        }

        var capTris = new List<int>();
        for (int i = 0; i < L; i++)
        {
            if ((depth[i] & 1) == 1) continue; // 穴ループは外周側で処理する

            // 外周ループは CCW（符号付き面積 > 0 → 法線 +w）に揃える。
            var outer = new List<int>(loops[i]);
            if (SignedArea(outer, pts) < 0f) outer.Reverse();

            // この外周に直接属する穴を集め、CW に揃える。
            var holes = new List<List<int>>();
            for (int j = 0; j < L; j++)
            {
                if (j == i || parent[j] != i || (depth[j] & 1) == 0) continue;
                var h = new List<int>(loops[j]);
                if (SignedArea(h, pts) > 0f) h.Reverse();
                holes.Add(h);
            }

            List<int> polygon = holes.Count > 0 ? BridgeHoles(outer, holes, pts) : outer;

            capTris.Clear();
            Triangulate(polygon, pts, capTris);

            for (int k = 0; k < capTris.Count; k += 3)
            {
                int A = capTris[k], B = capTris[k + 1], C = capTris[k + 2];
                // neg: CCW（法線 +w）, pos: 反転（法線 -w）
                neg.AddTri(capSub, NegCap(A), NegCap(B), NegCap(C));
                pos.AddTri(capSub, PosCap(A), PosCap(C), PosCap(B));
            }
        }
    }

    /// <summary>無向セグメント集合から閉ループ群を復元する（各頂点の次数は 2 を前提）。</summary>
    static List<List<int>> BuildLoops(List<(int a, int b)> segments)
    {
        var inc = new Dictionary<int, List<int>>();
        void AddInc(int vtx, int seg)
        {
            if (!inc.TryGetValue(vtx, out var list)) { list = new List<int>(); inc[vtx] = list; }
            list.Add(seg);
        }
        for (int s = 0; s < segments.Count; s++)
        {
            AddInc(segments[s].a, s);
            AddInc(segments[s].b, s);
        }

        var used = new bool[segments.Count];
        var loops = new List<List<int>>();

        for (int s = 0; s < segments.Count; s++)
        {
            if (used[s]) continue;
            used[s] = true;
            int start = segments[s].a;
            int cur = segments[s].b;
            var loop = new List<int> { start };

            int guard = 0;
            while (cur != start && guard++ <= segments.Count)
            {
                loop.Add(cur);
                int nextSeg = -1;
                foreach (int si in inc[cur])
                    if (!used[si]) { nextSeg = si; break; }
                if (nextSeg < 0) break;
                used[nextSeg] = true;
                var seg = segments[nextSeg];
                cur = seg.a == cur ? seg.b : seg.a;
            }

            if (loop.Count >= 3) loops.Add(loop);
        }
        return loops;
    }

    /// <summary>穴ループを外周ループへ橋渡し（ブリッジ）して 1 つの単純多角形にまとめる。</summary>
    static List<int> BridgeHoles(List<int> outer, List<List<int>> holes, Vector2[] pts)
    {
        var combined = new List<int>(outer);

        foreach (var hole in holes)
        {
            float best = float.MaxValue;
            int bestO = -1, bestH = -1;

            for (int oi = 0; oi < combined.Count; oi++)
            {
                Vector2 P = pts[combined[oi]];
                for (int hi = 0; hi < hole.Count; hi++)
                {
                    float d = (P - pts[hole[hi]]).sqrMagnitude;
                    if (d >= best) continue;
                    if (BridgeVisible(combined, hole, oi, hi, pts))
                    {
                        best = d; bestO = oi; bestH = hi;
                    }
                }
            }

            // 可視ペアが見つからなければ最短ペアにフォールバック。
            if (bestO < 0)
            {
                for (int oi = 0; oi < combined.Count; oi++)
                    for (int hi = 0; hi < hole.Count; hi++)
                    {
                        float d = (pts[combined[oi]] - pts[hole[hi]]).sqrMagnitude;
                        if (d < best) { best = d; bestO = oi; bestH = hi; }
                    }
            }

            var merged = new List<int>(combined.Count + hole.Count + 2);
            for (int i = 0; i <= bestO; i++) merged.Add(combined[i]);
            for (int j = 0; j < hole.Count; j++) merged.Add(hole[(bestH + j) % hole.Count]);
            merged.Add(hole[bestH]);        // 穴を閉じる
            merged.Add(combined[bestO]);    // 外周へ戻る
            for (int i = bestO + 1; i < combined.Count; i++) merged.Add(combined[i]);
            combined = merged;
        }
        return combined;
    }

    static bool BridgeVisible(List<int> combined, List<int> hole, int oi, int hi, Vector2[] pts)
    {
        Vector2 P = pts[combined[oi]];
        Vector2 Q = pts[hole[hi]];

        int cn = combined.Count;
        for (int i = 0; i < cn; i++)
        {
            int next = (i + 1) % cn;
            if (i == oi || next == oi) continue; // ブリッジ端点に接する辺は除外
            if (SegmentsProperlyIntersect(P, Q, pts[combined[i]], pts[combined[next]])) return false;
        }
        int hn = hole.Count;
        for (int i = 0; i < hn; i++)
        {
            int next = (i + 1) % hn;
            if (i == hi || next == hi) continue;
            if (SegmentsProperlyIntersect(P, Q, pts[hole[i]], pts[hole[next]])) return false;
        }
        return true;
    }

    /// <summary>単純多角形（CCW 想定、巻きは内部で補正）を耳刈り法で三角形化する。</summary>
    static void Triangulate(List<int> polygon, Vector2[] pts, List<int> outTris)
    {
        var v = new List<int>(polygon);
        if (v.Count < 3) return;
        if (SignedArea(v, pts) < 0f) v.Reverse(); // CCW に揃える → 法線 +w

        int count = v.Count;
        int guard = 0;
        int maxIter = count * count;

        while (count > 3 && guard++ < maxIter)
        {
            bool clipped = false;
            for (int i = 0; i < count; i++)
            {
                int ia = v[(i + count - 1) % count];
                int ib = v[i];
                int ic = v[(i + 1) % count];
                Vector2 A = pts[ia], B = pts[ib], C = pts[ic];

                if (Cross(B - A, C - B) <= 0f) continue; // 凹角または直線 → 耳ではない

                bool ear = true;
                for (int k = 0; k < count; k++)
                {
                    int vk = v[k];
                    if (vk == ia || vk == ib || vk == ic) continue;
                    Vector2 Pp = pts[vk];
                    // ブリッジで生じた重複頂点は判定から除外する。
                    if (Approximately(Pp, A) || Approximately(Pp, B) || Approximately(Pp, C)) continue;
                    if (PointInTriangle(Pp, A, B, C)) { ear = false; break; }
                }

                if (ear)
                {
                    outTris.Add(ia); outTris.Add(ib); outTris.Add(ic);
                    v.RemoveAt(i);
                    count--;
                    clipped = true;
                    break;
                }
            }
            if (!clipped) break; // 退化形状で進めない場合は打ち切り
        }

        if (count == 3)
        {
            outTris.Add(v[0]); outTris.Add(v[1]); outTris.Add(v[2]);
        }
    }

    // ---- 2D 幾何ヘルパ ----------------------------------------------------
    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    static float SignedArea(List<int> loop, Vector2[] pts)
    {
        float a = 0f;
        int n = loop.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2 p = pts[loop[i]];
            Vector2 q = pts[loop[(i + 1) % n]];
            a += p.x * q.y - q.x * p.y;
        }
        return a * 0.5f;
    }

    static bool Approximately(Vector2 a, Vector2 b)
        => (a - b).sqrMagnitude < 1e-12f;

    static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Cross(p - b, a - b);
        float d2 = Cross(p - c, b - c);
        float d3 = Cross(p - a, c - a);
        bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNeg && hasPos);
    }

    static bool PointInPolygon(Vector2 p, List<int> loop, Vector2[] pts)
    {
        bool inside = false;
        int n = loop.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            Vector2 a = pts[loop[i]];
            Vector2 b = pts[loop[j]];
            if (((a.y > p.y) != (b.y > p.y)) &&
                (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x))
                inside = !inside;
        }
        return inside;
    }

    static bool SegmentsProperlyIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        float d1 = Cross(d - c, a - c);
        float d2 = Cross(d - c, b - c);
        float d3 = Cross(b - a, c - a);
        float d4 = Cross(b - a, d - a);
        return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
               ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
    }

    // =====================================================================
    //  片側メッシュを組み立てるビルダ
    // =====================================================================
    class MeshBuilder
    {
        readonly Vector3[] srcVerts;
        readonly Vector3[] srcNorms;
        readonly Vector2[] srcUVs;
        readonly bool hasNormals;
        readonly bool hasUVs;
        readonly int[] remap; // 元頂点インデックス → このビルダ内インデックス（未追加は -1）

        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> norms = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] tris;

        public MeshBuilder(Vector3[] v, Vector3[] n, Vector2[] u, bool hn, bool hu, int subCount)
        {
            srcVerts = v; srcNorms = n; srcUVs = u;
            hasNormals = hn; hasUVs = hu;
            remap = new int[v.Length];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            tris = new List<int>[subCount];
            for (int i = 0; i < subCount; i++) tris[i] = new List<int>();
        }

        public int TriangleCount
        {
            get { int c = 0; foreach (var t in tris) c += t.Count; return c / 3; }
        }

        /// <summary>元メッシュの頂点を（重複追加せず）取り込む。</summary>
        public int AddOriginal(int o)
        {
            if (remap[o] >= 0) return remap[o];
            int idx = verts.Count;
            verts.Add(srcVerts[o]);
            if (hasNormals) norms.Add(srcNorms[o]);
            if (hasUVs) uvs.Add(srcUVs[o]);
            remap[o] = idx;
            return idx;
        }

        /// <summary>交点や断面の新規頂点を追加する。</summary>
        public int AddNew(Vector3 p, Vector3 n, Vector2 uv)
        {
            int idx = verts.Count;
            verts.Add(p);
            if (hasNormals) norms.Add(n);
            if (hasUVs) uvs.Add(uv);
            return idx;
        }

        public void AddTri(int sub, int a, int b, int c)
        {
            var list = tris[sub];
            list.Add(a); list.Add(b); list.Add(c);
        }

        /// <summary>
        /// このビルダの内容を、つながっている塊（連結成分）ごとに分解して Mesh のリストを返す。
        /// 頂点は位置で溶接して連結性を判定するため、ハードエッジや UV 継ぎ目で頂点が
        /// 分かれていても 1 つの塊として扱える。サブメッシュ構成は各塊で保持される。
        /// </summary>
        public List<Mesh> SplitIntoComponents()
        {
            var meshes = new List<Mesh>();
            int n = verts.Count;
            if (n == 0) return meshes;

            // 位置で頂点を溶接
            const float weld = 1e-4f;
            var weldMap = new Dictionary<(int, int, int), int>();
            var weldId = new int[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = verts[i];
                var key = (Mathf.RoundToInt(p.x / weld),
                           Mathf.RoundToInt(p.y / weld),
                           Mathf.RoundToInt(p.z / weld));
                if (!weldMap.TryGetValue(key, out int id)) { id = weldMap.Count; weldMap[key] = id; }
                weldId[i] = id;
            }

            // Union-Find で連結成分を求める
            var parent = new int[weldMap.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { int ra = Find(a), rb = Find(b); if (ra != rb) parent[ra] = rb; }

            foreach (var list in tris)
                for (int t = 0; t < list.Count; t += 3)
                {
                    Union(weldId[list[t]], weldId[list[t + 1]]);
                    Union(weldId[list[t + 1]], weldId[list[t + 2]]);
                }

            // 成分ごとに頂点をリマップしつつサブメッシュ三角形を振り分ける
            int subCount = tris.Length;
            var compIndex = new Dictionary<int, int>();   // root -> 成分番号
            var compVertMap = new List<int[]>();           // 成分ごと: builder頂点 -> 新頂点
            var compVerts = new List<List<Vector3>>();
            var compNorms = new List<List<Vector3>>();
            var compUVs = new List<List<Vector2>>();
            var compTris = new List<List<int>[]>();

            for (int s = 0; s < subCount; s++)
            {
                var list = tris[s];
                for (int t = 0; t < list.Count; t += 3)
                {
                    int root = Find(weldId[list[t]]);
                    if (!compIndex.TryGetValue(root, out int ci))
                    {
                        ci = compIndex.Count;
                        compIndex[root] = ci;
                        var map = new int[n];
                        for (int i = 0; i < n; i++) map[i] = -1;
                        compVertMap.Add(map);
                        compVerts.Add(new List<Vector3>());
                        compNorms.Add(new List<Vector3>());
                        compUVs.Add(new List<Vector2>());
                        var ta = new List<int>[subCount];
                        for (int k = 0; k < subCount; k++) ta[k] = new List<int>();
                        compTris.Add(ta);
                    }

                    int[] vmap = compVertMap[ci];
                    var cv = compVerts[ci];
                    var cn = compNorms[ci];
                    var cu = compUVs[ci];
                    var ct = compTris[ci][s];
                    for (int e = 0; e < 3; e++)
                    {
                        int ov = list[t + e];
                        int nv = vmap[ov];
                        if (nv < 0)
                        {
                            nv = cv.Count;
                            cv.Add(verts[ov]);
                            if (hasNormals) cn.Add(norms[ov]);
                            if (hasUVs) cu.Add(uvs[ov]);
                            vmap[ov] = nv;
                        }
                        ct.Add(nv);
                    }
                }
            }

            for (int ci = 0; ci < compVerts.Count; ci++)
                meshes.Add(BuildMesh(compVerts[ci], compNorms[ci], compUVs[ci], compTris[ci]));

            return meshes;
        }

        /// <summary>連結成分に分解せず、蓄積した内容をそのまま 1 つの Mesh にして返す。</summary>
        public Mesh ToSingleMesh() => BuildMesh(verts, norms, uvs, tris);

        Mesh BuildMesh(List<Vector3> v, List<Vector3> nrm, List<Vector2> uv, List<int>[] subTris)
        {
            var m = new Mesh { name = "CutMesh" };
            if (v.Count > 65535)
                m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            m.SetVertices(v);
            if (hasNormals) m.SetNormals(nrm);
            if (hasUVs) m.SetUVs(0, uv);

            m.subMeshCount = subTris.Length;
            for (int i = 0; i < subTris.Length; i++)
                m.SetTriangles(subTris[i], i, true);

            if (!hasNormals) m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
