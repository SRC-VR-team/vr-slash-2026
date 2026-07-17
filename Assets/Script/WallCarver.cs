using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 壁メッシュに「凸ポリゴンの穴」を貫通方向へくり抜くユーティリティ。
///
/// 方針（ブーリアン差分を平面カットの繰り返しで実現）:
///   穴の閉ループ（凸・順序付き）の各辺と「貫通方向 d」が 1 枚の側面平面を定義する。
///   穴の角柱（プリズム）＝それら側面ハーフスペースの共通部分。
///   壁 − プリズム は「凸減算の標準分解」で、辺の数だけ平面カットすれば得られる:
///
///     remainder = 壁
///     foreach 側面平面 H（法線は壁を残す“外側”を向ける）:
///         (keep, inside) = remainder を H で 2 分割
///         keep を確定（残す）
///         remainder = inside
///     最後の remainder ＝ プリズム部分 → 破棄（これが穴）
///
///   各カットは MeshCut.SliceLocal を使う（断面 cap が自動生成され、穴の内壁が閉じる）。
///   壁自身のメッシュが前後面を閉じるため、d 方向の前後平面でのカットは不要（貫通前提）。
///
/// 制限（MVP）:
///   - 穴ループは凸であること（凹は未対応。三角分割して各三角プリズムを引けば拡張可能）。
///   - 穴は壁を完全貫通すること。
///   - 壁メッシュは Read/Write Enabled が ON であること。
/// </summary>
public static class WallCarver
{
    // 単位ベクトル同士の外積（= sinθ）に対する平行判定しきい値（スケール非依存）。
    const float ParallelEpsilon = 1e-8f;

    /// <summary>
    /// wall に loopWorld（凸・順序付きの閉ループ頂点。ワールド座標）の断面形状で
    /// punchDirWorld 方向へ貫通する穴をくり抜く。
    /// 成功時は穴あき壁の新しい GameObject を返し、元の wall は破棄する。
    /// 失敗時（横切らない等）は null を返し、元の wall はそのまま残る。
    /// </summary>
    public static GameObject Carve(GameObject wall, IList<Vector3> loopWorld, Vector3 punchDirWorld,
                                   Material capMaterial = null)
    {
        if (wall == null || loopWorld == null || loopWorld.Count < 3) return null;

        var filter = wall.GetComponent<MeshFilter>();
        var renderer = wall.GetComponent<MeshRenderer>();
        if (filter == null || filter.sharedMesh == null) return null;
        Mesh srcMesh = filter.sharedMesh;
        if (!srcMesh.isReadable)
        {
            Debug.LogWarning("[WallCarver] 壁メッシュの Read/Write Enabled が OFF です。");
            return null;
        }

        Transform tf = wall.transform;

        // ---- ループ・貫通方向をローカル空間へ ----------------------------------
        int n = loopWorld.Count;
        var loop = new Vector3[n];
        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            loop[i] = tf.InverseTransformPoint(loopWorld[i]);
            centroid += loop[i];
        }
        centroid /= n;
        Vector3 dir = tf.InverseTransformVector(punchDirWorld);
        if (dir.sqrMagnitude < 1e-12f) // 真にゼロ方向のときだけ中止（スケール非依存）
        {
            Debug.LogWarning("[WallCarver] 貫通方向がゼロです。");
            return null;
        }
        dir.Normalize();

        // ---- 側面平面で順に削る -----------------------------------------------
        Mesh remainder = srcMesh;
        var kept = new List<Mesh>(n);

        for (int i = 0; i < n; i++)
        {
            Vector3 a = loop[i];
            Vector3 b = loop[(i + 1) % n];

            // 辺と貫通方向はともに単位化して外積（スケールに依存しない平行判定）。
            Vector3 edge = (b - a).normalized;
            Vector3 normal = Vector3.Cross(edge, dir);
            if (normal.sqrMagnitude < ParallelEpsilon) continue; // 辺が貫通方向とほぼ平行 → 側面なし
            normal.Normalize();

            // 法線を「残す外側」に向ける（凸ループの重心は内側にある）。
            if (Vector3.Dot(normal, centroid - a) > 0f) normal = -normal;

            if (MeshCut.SliceLocal(remainder, normal, a, capMaterial, out Mesh keep, out Mesh inside))
            {
                kept.Add(keep);     // 外側スラブを確定
                remainder = inside; // 内側（プリズム側）を次の平面へ
            }
            else
            {
                // この平面は remainder を横切らない。重心側でどちらにあるか判定。
                float d = Vector3.Dot(normal, remainder.bounds.center - a);
                if (d >= 0f)
                {
                    // remainder 全体が外側 → ループが壁を囲っていない。穴は成立しない。
                    Debug.LogWarning($"[WallCarver] 辺 {i} の側面平面が壁を横切らず、壁が外側にあります。" +
                                     "輪郭が壁面の外にある／貫通方向が違う可能性があります。");
                    return null;
                }
                // remainder 全体が内側 → この平面では削れない。そのまま次へ。
            }
        }

        // 最後の remainder ＝ プリズム本体（穴）→ 破棄。
        if (kept.Count == 0)
        {
            // どの側面平面も壁を切れなかった＝輪郭が壁より大きい/壁の外、等。
            Debug.LogWarning("[WallCarver] 残すスラブが 0 枚でした。輪郭が壁より大きい／" +
                             "壁面からずれている可能性があります。");
            return null;
        }

        // ---- 残ったスラブを 1 メッシュに結合 ----------------------------------
        Mesh combined = CombineMeshes(kept);
        if (combined == null) return null;

        // ---- 穴あき壁の GameObject を生成 -------------------------------------
        int subMeshCount = srcMesh.subMeshCount;
        bool separateCap = capMaterial != null;
        int outSubMeshCount = subMeshCount + (separateCap ? 1 : 0);
        Material[] srcMats = renderer != null ? renderer.sharedMaterials : new Material[0];
        Material[] outMats = new Material[outSubMeshCount];
        for (int i = 0; i < subMeshCount; i++)
            outMats[i] = i < srcMats.Length ? srcMats[i] : null;
        if (separateCap) outMats[subMeshCount] = capMaterial;

        var go = new GameObject(wall.name + "_Holed");
        go.transform.SetParent(tf.parent, false);
        go.transform.SetPositionAndRotation(tf.position, tf.rotation);
        go.transform.localScale = tf.localScale;
        go.tag = wall.tag;
        go.layer = wall.layer;

        go.AddComponent<MeshFilter>().sharedMesh = combined;
        go.AddComponent<MeshRenderer>().sharedMaterials = outMats;
        // 壁は動かさない想定なので非 convex の MeshCollider を付ける（Rigidbody は付けない）。
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = combined;

        if (Application.isPlaying) Object.Destroy(wall);
        else Object.DestroyImmediate(wall);

        return go;
    }

    /// <summary>
    /// 同一ローカル空間・同一サブメッシュ構成のメッシュ群を 1 つに結合する。
    /// （各スラブ間の重なり面は壁内部に隠れるため、そのまま結合してよい。）
    /// </summary>
    static Mesh CombineMeshes(List<Mesh> meshes)
    {
        if (meshes.Count == 0) return null;
        int subCount = meshes[0].subMeshCount;

        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var subTris = new List<int>[subCount];
        for (int s = 0; s < subCount; s++) subTris[s] = new List<int>();

        bool hasUVs = true;
        foreach (var m in meshes)
            if (m.uv == null || m.uv.Length != m.vertexCount) { hasUVs = false; break; }

        foreach (var m in meshes)
        {
            int baseIndex = verts.Count;
            Vector3[] mv = m.vertices;
            Vector3[] mn = m.normals;
            Vector2[] mu = hasUVs ? m.uv : null;

            verts.AddRange(mv);
            if (mn != null && mn.Length == mv.Length) norms.AddRange(mn);
            else for (int i = 0; i < mv.Length; i++) norms.Add(Vector3.up); // 後で再計算
            if (hasUVs) uvs.AddRange(mu);

            int ms = Mathf.Min(subCount, m.subMeshCount);
            for (int s = 0; s < ms; s++)
            {
                int[] t = m.GetTriangles(s);
                var dst = subTris[s];
                for (int k = 0; k < t.Length; k++) dst.Add(t[k] + baseIndex);
            }
        }

        var mesh = new Mesh { name = "HoledWall" };
        if (verts.Count > 65535)
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        if (hasUVs) mesh.SetUVs(0, uvs);
        mesh.subMeshCount = subCount;
        for (int s = 0; s < subCount; s++)
            mesh.SetTriangles(subTris[s], s, true);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
