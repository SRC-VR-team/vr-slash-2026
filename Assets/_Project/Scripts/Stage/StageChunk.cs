using UnityEngine;

/// <summary>
/// ステージ1つ分（本体＋直後の休息区間）の器（#33）。
/// <b>Entry / Exit / StageId を公開するだけ</b>で、接続の計算は StageStreamer（#60）が行う。
/// チャンク側は自分がどこに置かれるかを知らない。
///
/// ★このルートは<b>非アクティブで保存する</b>。
///   同じ Prefab を Stage1 / Stage2 で使い回すので、
///   生成 → AssignStageId（番号を配る）→ SetActive(true) の順で Awake を走らせる必要がある。
///   非アクティブなら Instantiate で Awake が走らない。
/// </summary>
public sealed class StageChunk : MonoBehaviour
{
    [Header(
        "前のチャンクの Exit に重ねる基準点（ルートの原点でなくてよい。Exit と同じ向きにそろえる）"
    )]
    [SerializeField]
    private Transform _entry;

    [Header("次のチャンクの Entry が来る位置（船が出ていく向きに向ける）")]
    [SerializeField]
    private Transform _exit;

    public Transform Entry => _entry;

    public Transform Exit => _exit;

    public int StageId { get; private set; }

    /// <summary>
    /// 生成時に固有の番号を配る（#60 が SetActive の直前に呼ぶ）。
    ///
    /// ★waveId はチャンク内ではローカル番号（1,2,3）で置き、ここでオフセットを足して全体で一意にする。
    ///   こうしないと、同じ Prefab を2回使ったとき waveId=1 が2組登録されて衝突する。
    /// </summary>
    public void AssignStageId(int stageId, bool isFinal)
    {
        StageId = stageId;
        int waveOffset = stageId * 100; // Stage1 → 101,102,103 / Stage2 → 201,...

        foreach (SpawnPoint x in GetComponentsInChildren<SpawnPoint>(true))
        {
            x.AssignWaveOffset(waveOffset);
        }

        foreach (StageTrigger x in GetComponentsInChildren<StageTrigger>(true))
        {
            x.AssignWaveOffset(waveOffset);
        }

        foreach (StageGoal x in GetComponentsInChildren<StageGoal>(true))
        {
            x.AssignStageId(stageId, isFinal);
        }

        foreach (StageAnchor x in GetComponentsInChildren<StageAnchor>(true))
        {
            x.AssignStageId(stageId);
        }

        // ★ShipPathRegistry は stageId で引くので、経路にも番号が要る。
        foreach (ShipPath x in GetComponentsInChildren<ShipPath>(true))
        {
            x.AssignStageId(stageId);
        }

        // ★Tube の扉は自分のステージが終わったときだけ開く。先読みした先の扉まで開かないように番号を配る。
        foreach (IntersectionalGate x in GetComponentsInChildren<IntersectionalGate>(true))
        {
            x.AssignStageId(stageId);
        }
    }

    private void OnDrawGizmos()
    {
        if (_entry != null)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(_entry.position, 0.4f);
            Gizmos.DrawLine(_entry.position, _entry.position + _entry.forward * 2f);
        }

        if (_exit != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(_exit.position, 0.4f);
            Gizmos.DrawLine(_exit.position, _exit.position + _exit.forward * 2f);
        }
    }
}
