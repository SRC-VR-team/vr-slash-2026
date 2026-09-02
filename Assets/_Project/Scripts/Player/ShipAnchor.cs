using UnityEngine;

/// <summary>
/// 船に追従して表示するものの取り付け位置（#32）。
/// このコンポーネントを付けた空 GameObject の姿勢を ShipAnchorRegistry に名乗る。
/// UI 側（#54 など）は PlayerRig を開かず、Registry 越しに位置を取る（§3.3）。
///
/// ★StageAnchor（#35）と違い、<b>毎フレーム登録し直す</b>。
///   StageAnchor が置かれているステージは動かないので Awake の1回で足りるが、
///   船は走行中ずっと動く。Registry が持つのは Transform ではなく Pose（値）なので、
///   1回だけ名乗ると1フレーム目の姿勢で固まり、UI が出発地点に取り残される。
///
/// ★実行順の約束
///   ShipMover は Update で船を動かす。だから登録は LateUpdate で行う
///   （Unity は全ての Update を回してから LateUpdate を回すので、必ず移動後の姿勢になる）。
///   さらに DefaultExecutionOrder を負にして、同じ LateUpdate で読む側
///   （GameOverPanel など）より先に登録が済むようにしている。
///   これが無いと LateUpdate 同士の順序が保証されず、1フレーム古い姿勢を読むことがある。
/// </summary>
[DefaultExecutionOrder(-50)]
public sealed class ShipAnchor : MonoBehaviour
{
    [Header("どの用途の印か")]
    [SerializeField]
    private ShipAnchorId _id = ShipAnchorId.ResultPanel;

    private void OnEnable()
    {
        // Start で読む相手のために、最初の LateUpdate を待たずに1回名乗っておく。
        Publish();
    }

    private void OnDisable()
    {
        // ★消えるときは取り下げる。残すと UI が古い位置に貼り付いたままになる。
        ShipAnchorRegistry.Unregister(_id);
    }

    private void LateUpdate()
    {
        Publish();
    }

    private void Publish()
    {
        ShipAnchorRegistry.Register(_id, new Pose(transform.position, transform.rotation));
    }

    /// <summary>
    /// 取り付け位置は実機で必ず調整するので、見えないと詰む（StageAnchor と同じ理由）。
    /// forward がパネルの正面になる。
    /// </summary>
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireCube(transform.position, new Vector3(0.6f, 0.4f, 0.05f));
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.5f);
    }
}
