using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// WallCarver の動作確認用。剣を介さず、壁の中心に四角い穴を直接くり抜く。
/// インスペクタの歯車メニュー →「Carve Square Hole」/「Carve On New Test Cube」で実行。
///
/// 壁のピボット位置・回転・スケールに依存しないよう、メッシュのローカル bounds を基準に
/// 輪郭を作り、最も薄い軸（＝壁の厚み方向）を貫通方向として自動選択する。
/// </summary>
public class CarveTest : MonoBehaviour
{
    [Tooltip("穴を空けたい壁（MeshFilter / MeshRenderer 必須・メッシュは Read/Write ON）")]
    public GameObject wall;

    [Tooltip("断面（穴の内壁）マテリアル（任意）")]
    public Material capMat;

    [Range(0.05f, 0.45f)]
    [Tooltip("穴の半径（壁面サイズに対する割合）。0.3 なら壁面の約 60% 四方の穴。")]
    public float holeRatio = 0.3f;

    [ContextMenu("Carve Square Hole")]
    void CarveSquare() => CarveOn(wall);

    /// <summary>
    /// アルゴリズム検証用に、Unity 標準 Cube（確実に閉じた凸の箱）を生成してくり抜く。
    /// これが綺麗に成功するなら、失敗は「壁メッシュが箱でない」ことが原因と切り分けられる。
    /// </summary>
    [ContextMenu("Carve On New Test Cube")]
    void CarveTestCube()
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "TestWall";
        cube.transform.position = wall != null ? wall.transform.position : Vector3.zero;
        cube.transform.localScale = new Vector3(2f, 2f, 0.3f); // 壁らしい箱（厚み 0.3）
        CarveOn(cube);
    }

    void CarveOn(GameObject target)
    {
        if (target == null) { Debug.LogWarning("[CarveTest] 対象が未設定です。"); return; }

        var filter = target.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null)
        {
            Debug.LogWarning("[CarveTest] 対象に MeshFilter / メッシュがありません。");
            return;
        }
        Mesh mesh = filter.sharedMesh;
        if (!mesh.isReadable)
        {
            Debug.LogWarning("[CarveTest] メッシュの Read/Write Enabled が OFF です。");
            return;
        }

        Transform tf = target.transform;
        Bounds lb = mesh.bounds;          // ローカル空間の境界（ピボットに依存しない実際の中心）
        Vector3 c = lb.center;
        Vector3 size = lb.size;

        // 最も薄い軸 = 壁の厚み方向 = 貫通方向。残り 2 軸を輪郭の面に使う。
        int thin = 0;
        if (size[1] < size[thin]) thin = 1;
        if (size[2] < size[thin]) thin = 2;
        int uAxis = (thin + 1) % 3;
        int vAxis = (thin + 2) % 3;

        Vector3 U = Axis(uAxis), V = Axis(vAxis);
        float hu = size[uAxis] * holeRatio;
        float hv = size[vAxis] * holeRatio;

        // ローカルで四角ループ → ワールドへ変換（回転・スケール・ピボットに依存しない）。
        var localLoop = new Vector3[]
        {
            c - U * hu - V * hv,
            c + U * hu - V * hv,
            c + U * hu + V * hv,
            c - U * hu + V * hv,
        };
        var loop = new List<Vector3>(4);
        foreach (var p in localLoop) loop.Add(tf.TransformPoint(p));

        Vector3 punchDir = tf.TransformDirection(Axis(thin));

        Debug.Log($"[CarveTest] {target.name}: bounds size={size}, 貫通軸={thin}（厚み {size[thin]:F3}）, " +
                  $"穴 {hu * 2:F3}×{hv * 2:F3}（ローカル）");

        GameObject holed = WallCarver.Carve(target, loop, punchDir, capMat);
        if (holed == null) Debug.LogWarning("[CarveTest] くり抜き失敗（上の WallCarver ログに理由）");
        else Debug.Log("[CarveTest] くり抜き成功: " + holed.name);
    }

    static Vector3 Axis(int i)
    {
        Vector3 v = Vector3.zero;
        v[i] = 1f;
        return v;
    }
}
