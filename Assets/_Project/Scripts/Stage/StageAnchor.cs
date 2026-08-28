using UnityEngine;

/// <summary>
/// 「UI を出してほしい位置」を示す印（#35）。<b>置く物そのものの位置ではない。</b>
/// パネル本体は UI 側（#50 #54）が Registry を読んで自分で移動する。
///
/// Dock はチャンクに属さないので stageId = 0 のまま。
/// チャンク内のもの（UpgradeGate）は StageChunk.AssignStageId が番号を配る。
/// </summary>
public sealed class StageAnchor : MonoBehaviour
{
    [Header("どの用途の印か")]
    [SerializeField]
    private StageAnchorId _id;

    [Header("どのステージのものか（Dock は 0。チャンク内は生成時に配られる）")]
    [SerializeField]
    private int _stageId;

    /// <summary>#60 の Streamer が SetActive の直前に呼ぶ。Inspector では設定しない。</summary>
    public void AssignStageId(int stageId)
    {
        _stageId = stageId;
    }

    private void Awake()
    {
        StageAnchorRegistry.Register(
            _id,
            _stageId,
            new Pose(transform.position, transform.rotation)
        );
    }

    private void OnDestroy()
    {
        StageAnchorRegistry.Unregister(_id, _stageId);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = _id == StageAnchorId.Dock ? Color.cyan : Color.magenta;
        Gizmos.DrawWireCube(transform.position, new Vector3(0.6f, 0.4f, 0.05f));
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.5f);
    }
}
