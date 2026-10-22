using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 部品が分かれたモデル（骨で動くものを含む）を、<b>今見えている姿勢のまま</b>
/// 1 つのメッシュに焼き付ける。MeshCut は MeshFilter 1 つしか切れないので、その前段に使う。
///
/// ★SkinnedMeshRenderer の sharedMesh は基本姿勢（T ポーズ等）のままなので、そのまま使うと
///   見えていない姿勢の形で切れてしまう。BakeMesh で今の姿勢を取り出す。
/// ★マテリアルが同じ部品は 1 つのサブメッシュにまとめる（サブメッシュが部品の数だけ増えないように）。
/// </summary>
public static class CutMeshBaker
{
    /// <summary>
    /// root 以下の見えている MeshRenderer / SkinnedMeshRenderer を 1 つにまとめた GameObject を作る。
    /// 作った GameObject は root と同じ親・同じ位置・回転・スケールに置かれ、見た目は root と重なる。
    /// まとめる物が無ければ null。
    /// </summary>
    public static GameObject Bake(Transform root, string name)
    {
        var groups = new Dictionary<Material, List<CombineInstance>>();
        var order = new List<Material>(); // マテリアルの並び（毎回同じ順にする）
        var temporary = new List<Mesh>(); // BakeMesh で作った一時メッシュ。最後に捨てる

        Matrix4x4 toRoot = root.worldToLocalMatrix;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled)
            {
                continue;
            }

            Mesh mesh;
            Matrix4x4 matrix;

            if (renderer is SkinnedMeshRenderer skinned)
            {
                if (skinned.sharedMesh == null)
                {
                    continue;
                }

                // useScale: true で、Renderer の拡大縮小まで含めた今の姿勢を取り出す。
                // そのぶん行列には拡大縮小を入れない（二重にかかる）。
                mesh = new Mesh();
                skinned.BakeMesh(mesh, true);
                temporary.Add(mesh);
                Transform t = skinned.transform;
                matrix = toRoot * Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            }
            else if (renderer is MeshRenderer)
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }

                mesh = filter.sharedMesh;
                matrix = toRoot * renderer.transform.localToWorldMatrix;
            }
            else
            {
                continue; // パーティクル・ライン等は切らない
            }

            Material[] materials = renderer.sharedMaterials;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                Material material = sub < materials.Length ? materials[sub] : null;
                if (material == null)
                {
                    continue;
                }

                if (!groups.TryGetValue(material, out List<CombineInstance> list))
                {
                    list = new List<CombineInstance>();
                    groups.Add(material, list);
                    order.Add(material);
                }

                list.Add(
                    new CombineInstance
                    {
                        mesh = mesh,
                        subMeshIndex = sub,
                        transform = matrix,
                    }
                );
            }
        }

        if (order.Count == 0)
        {
            DestroyAll(temporary);
            return null;
        }

        // マテリアルごとに 1 つのメッシュへまとめ、それをサブメッシュとして並べる。
        var perMaterial = new CombineInstance[order.Count];
        var groupMeshes = new List<Mesh>();
        for (int i = 0; i < order.Count; i++)
        {
            var groupMesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            groupMesh.CombineMeshes(groups[order[i]].ToArray(), true, true);
            groupMeshes.Add(groupMesh);
            perMaterial[i] = new CombineInstance
            {
                mesh = groupMesh,
                transform = Matrix4x4.identity,
            };
        }

        var combined = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        combined.CombineMeshes(perMaterial, false, false);

        DestroyAll(temporary);
        DestroyAll(groupMeshes);

        var go = new GameObject(name);
        go.transform.SetParent(root.parent, false);
        go.transform.localPosition = root.localPosition;
        go.transform.localRotation = root.localRotation;
        go.transform.localScale = root.localScale;
        go.AddComponent<MeshFilter>().sharedMesh = combined;
        go.AddComponent<MeshRenderer>().sharedMaterials = order.ToArray();
        return go;
    }

    private static void DestroyAll(List<Mesh> meshes)
    {
        foreach (Mesh m in meshes)
        {
            Object.Destroy(m);
        }
    }
}
