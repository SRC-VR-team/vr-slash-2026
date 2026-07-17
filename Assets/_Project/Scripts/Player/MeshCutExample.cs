using UnityEngine;

/// <summary>
/// MeshCut の動作確認用コンポーネント。
/// この GameObject 自身を、指定した平面で 2 分割する。
///
/// 使い方:
///   1. MeshFilter / MeshRenderer を持つオブジェクト（＝メッシュ本体）にアタッチする。
///      ※ FBX の場合はルートではなく、メッシュが付いた「子オブジェクト」に付けること。
///      ※ メッシュは Read/Write Enabled を ON にしておくこと。
///   2. 再生（Play）すると autoCutDelay 秒後に自動で切断される。
///      または、コンポーネント右上の「⋮」→ "Cut Now"、Space キーでも実行できる。
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class MeshCutExample : MonoBehaviour
{
    [Header("切断設定")]
    [Tooltip("断面に割り当てるマテリアル（未設定ならサブメッシュ 0 と同じ扱い）")]
    public Material capMaterial;

    [Tooltip("切断平面の法線（このオブジェクトのローカル空間基準）。上下に割るなら (0,1,0)")]
    public Vector3 planeNormal = Vector3.up;

    [Header("物理・演出")]
    [Tooltip("切断後の破片に Rigidbody + MeshCollider を付けて落下させる")]
    public bool addPhysics = true;

    [Tooltip("切断直後に左右へ分かれる勢い（0 でただ落下）")]
    public float separationImpulse = 1.5f;

    [Header("自動実行")]
    [Tooltip("Play 開始から何秒後に自動で切るか（0 以下なら自動実行しない）")]
    public float autoCutDelay = 1.0f;

    void Start()
    {
        if (autoCutDelay > 0f)
            Invoke(nameof(CutNow), autoCutDelay);
    }

    void Update()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Space)) CutNow();
#endif
    }

    [ContextMenu("Cut Now")]
    public void CutNow()
    {
        // ローカル法線をワールドへ変換し、オブジェクト中心を通る平面を作る。
        Vector3 worldNormal = transform.TransformDirection(planeNormal).normalized;
        var plane = new Plane(worldNormal, transform.position);

        GameObject[] pieces = MeshCut.Cut(gameObject, plane, capMaterial);
        if (pieces == null)
        {
            Debug.LogWarning("[MeshCutExample] 切断されませんでした。" +
                             "平面がメッシュを横切っていないか、メッシュの Read/Write Enabled が OFF です。");
            return;
        }

        if (!addPhysics) return;

        // 破片は 2 つとは限らない（H 型などは 3 つ以上に分かれる）。
        // 各破片の重心が切断平面のどちら側にあるかで、突き放す向きを決める。
        Vector3 planePoint = transform.position;
        foreach (var piece in pieces)
        {
            var col = piece.AddComponent<MeshCollider>();
            col.convex = true; // 動的 Rigidbody には凸コライダーが必要
            var rb = piece.AddComponent<Rigidbody>();

            Vector3 center = piece.GetComponent<MeshRenderer>().bounds.center;
            float side = Vector3.Dot(center - planePoint, worldNormal);
            Vector3 dir = side >= 0f ? worldNormal : -worldNormal;
            rb.AddForce(dir * separationImpulse, ForceMode.Impulse);
        }
    }
}
