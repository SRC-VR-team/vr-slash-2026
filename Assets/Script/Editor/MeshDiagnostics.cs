using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 選択したメッシュの異常（NaN 座標・重複面・極端なスケール/サイズ等）を検査して Console に出力する。
/// 使い方:
///   - シーン上のモデル（MeshFilter を持つ子オブジェクト）を選択、
///     または Project で Mesh / FBX を選択した状態で
///   - メニュー「Tools → Mesh Diagnostics → Inspect Selected」を実行。
/// </summary>
public static class MeshDiagnostics
{
    [MenuItem("Tools/Mesh Diagnostics/Inspect Selected")]
    static void Inspect()
    {
        var go = Selection.activeGameObject;
        Mesh mesh = null;
        Transform tf = null;

        if (go != null)
        {
            var mf = go.GetComponentInChildren<MeshFilter>();
            if (mf != null) { mesh = mf.sharedMesh; tf = mf.transform; }
        }
        if (mesh == null)
            mesh = Selection.activeObject as Mesh;

        if (mesh == null)
        {
            Debug.LogWarning("[MeshDiagnostics] MeshFilter を持つ GameObject か、Mesh アセットを選択してください。");
            return;
        }

        if (!mesh.isReadable)
        {
            Debug.LogWarning($"[MeshDiagnostics] '{mesh.name}' は Read/Write Enabled が OFF のため検査できません。");
            return;
        }

        Vector3[] verts = mesh.vertices;
        Vector3[] norms = mesh.normals;

        // ---- 基本情報 -------------------------------------------------------
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"==== Mesh Diagnostics: '{mesh.name}' ====");
        sb.AppendLine($"vertices = {verts.Length}, subMeshes = {mesh.subMeshCount}");
        sb.AppendLine($"bounds: center = {mesh.bounds.center}, size = {mesh.bounds.size}");
        if (tf != null)
            sb.AppendLine($"Transform lossyScale = {tf.lossyScale}  (ワールド実サイズ = {Vector3.Scale(mesh.bounds.size, tf.lossyScale)})");

        // ---- NaN / Inf チェック --------------------------------------------
        int nanPos = 0, nanNrm = 0, zeroNrm = 0;
        for (int i = 0; i < verts.Length; i++)
        {
            if (IsBad(verts[i])) nanPos++;
            if (norms != null && norms.Length == verts.Length)
            {
                if (IsBad(norms[i])) nanNrm++;
                else if (norms[i].sqrMagnitude < 1e-8f) zeroNrm++;
            }
        }
        sb.AppendLine($"NaN/Inf 頂点座標 = {nanPos}   NaN/Inf 法線 = {nanNrm}   ゼロ長法線 = {zeroNrm}");

        // ---- 重複面（同一3頂点を共有する三角形）チェック --------------------
        int degenerate = 0, duplicate = 0;
        var seen = new HashSet<(int, int, int)>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            int[] tris = mesh.GetTriangles(s);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                if (a == b || b == c || a == c) { degenerate++; continue; }
                // 頂点インデックスを昇順に並べて面の同一性を判定
                int x = a, y = b, z = c;
                Sort3(ref x, ref y, ref z);
                if (!seen.Add((x, y, z))) duplicate++;
            }
        }
        sb.AppendLine($"退化三角形（面積ゼロ）= {degenerate}   重複面(インデックス一致) = {duplicate}");

        // ---- 位置ベースの重複面（別頂点で同位置に重なる面）------------------
        // 頂点を位置で溶接してから面の同一性を判定する。これで「二重化されたメッシュ」を検出できる。
        const float weld = 1e-4f;
        var weldId = new int[verts.Length];
        var weldMap = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < verts.Length; i++)
        {
            var key = (Mathf.RoundToInt(verts[i].x / weld),
                       Mathf.RoundToInt(verts[i].y / weld),
                       Mathf.RoundToInt(verts[i].z / weld));
            if (!weldMap.TryGetValue(key, out int id)) { id = weldMap.Count; weldMap[key] = id; }
            weldId[i] = id;
        }
        int coincident = 0;
        var seenPos = new HashSet<(int, int, int)>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            int[] tris = mesh.GetTriangles(s);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int x = weldId[tris[t]], y = weldId[tris[t + 1]], z = weldId[tris[t + 2]];
                if (x == y || y == z || x == z) continue;
                Sort3(ref x, ref y, ref z);
                if (!seenPos.Add((x, y, z))) coincident++;
            }
        }
        sb.AppendLine($"位置が重なる面（二重メッシュ）= {coincident}   （溶接後の実頂点数 = {weldMap.Count}）");

        // ---- 子メッシュ / マテリアルスロット情報 ----------------------------
        if (go != null)
        {
            var renderers = go.GetComponentsInChildren<MeshRenderer>();
            sb.AppendLine($"子の MeshRenderer 数 = {renderers.Length}");
            int slot = 0;
            foreach (var r in renderers) slot += r.sharedMaterials.Length;
            sb.AppendLine($"マテリアルスロット合計 = {slot}");

            // 各マテリアルのシェーダーと主要プロパティをダンプ
            foreach (var r in renderers)
            {
                foreach (var mat in r.sharedMaterials)
                {
                    if (mat == null) { sb.AppendLine("  [Material] <None / Missing>"); continue; }
                    sb.AppendLine($"  [Material] '{mat.name}'  shader = '{mat.shader.name}'");
                    DumpFloat(sb, mat, "_Metallic");
                    DumpFloat(sb, mat, "_Smoothness");
                    DumpFloat(sb, mat, "_Glossiness"); // Built-in Standard 系
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        Color e = mat.GetColor("_EmissionColor");
                        bool on = mat.IsKeywordEnabled("_EMISSION");
                        sb.AppendLine($"    _EmissionColor = {e}  (EMISSION keyword: {on})");
                    }
                    if (mat.HasProperty("_Surface"))
                        sb.AppendLine($"    _Surface = {mat.GetFloat("_Surface")} (0=Opaque,1=Transparent)");
                    sb.AppendLine($"    renderQueue = {mat.renderQueue}");
                }
            }
        }

        // ---- 判定コメント ---------------------------------------------------
        sb.AppendLine("---- 推定 ----");
        if (nanPos > 0 || nanNrm > 0)
            sb.AppendLine("★ 不正値(NaN/Inf)が含まれています → メッシュデータ破損。元のFBXを再エクスポート推奨。");
        if (duplicate > 0 || coincident > 0)
            sb.AppendLine("★ 重なった面があります → Z-fighting でチラつく主因。モデリング側で重複/裏面を削除。");
        if (tf != null)
        {
            Vector3 world = Vector3.Scale(mesh.bounds.size, tf.lossyScale);
            float maxDim = Mathf.Max(world.x, Mathf.Max(world.y, world.z));
            if (maxDim > 1000f || maxDim < 0.001f)
                sb.AppendLine($"★ ワールドサイズが極端({maxDim:F4}) → 深度精度の破綻でチラつく可能性。Scale Factor を調整。");
        }
        if (nanPos == 0 && nanNrm == 0 && duplicate == 0)
            sb.AppendLine("メッシュ自体に明らかな異常は検出されませんでした。");

        Debug.Log(sb.ToString());
    }

    static void DumpFloat(System.Text.StringBuilder sb, Material mat, string prop)
    {
        if (mat.HasProperty(prop))
            sb.AppendLine($"    {prop} = {mat.GetFloat(prop)}");
    }

    static bool IsBad(Vector3 v)
        => float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)
        || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z);

    static void Sort3(ref int a, ref int b, ref int c)
    {
        if (a > b) (a, b) = (b, a);
        if (b > c) (b, c) = (c, b);
        if (a > b) (a, b) = (b, a);
    }
}
