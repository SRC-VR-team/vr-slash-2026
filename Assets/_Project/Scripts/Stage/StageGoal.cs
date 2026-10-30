using UnityEngine;

/// <summary>
/// ステージのゴール（#34）。船が通過したら「ゴールに着いた」という<b>事実</b>を報告する。
/// それがクリアを意味するかどうかは System が解釈する（#55）。
///
/// ★_isFinalStage は<b>ステージ構成データ</b>なのでトリガー自身が持つ。
///   System 側に if (stageId == 2) と書くと、ステージが増えたときに壊れる。
/// </summary>
public sealed class StageGoal : MonoBehaviour
{
    [Header("どのステージのゴールか（生成時に配られる）")]
    [SerializeField]
    private int _stageId = 1;

    [Header("最終ステージのゴールか（true なら Cleared、false なら Intermission へ）")]
    [SerializeField]
    private bool _isFinalStage;

    [Header("シャッター開閉用スクリプト")]
    [SerializeField]
    private ShutterController _shutter;

    private bool _fired;

    private BoxCollider _box;

    /// <summary>★速いと箱を飛び越えて OnTriggerEnter が来ないので、通った線でも調べる。</summary>
    private readonly ShipPassage _passage = new ShipPassage();

    /// <summary>#60 の Streamer が SetActive の直前に呼ぶ。Inspector では設定しない。</summary>
    public void AssignStageId(int stageId, bool isFinal)
    {
        _stageId = stageId;
        _isFinalStage = isFinal;
    }

    private void Awake()
    {
        _box = GetComponent<BoxCollider>();
    }

    private void Update()
    {
        if (!_fired && _passage.Crossed(_box))
        {
            Fire();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        Fire();
    }

    private void Fire()
    {
        if (_fired)
        {
            return;
        }

        _fired = true;
        GameManager.Instance?.ReportGoalReached(_stageId, _isFinalStage);
        if (_shutter == null)
        {
            Debug.Log("シャッターは閉まりません。");
            return;
        }
        _shutter.Close();
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = _isFinalStage ? Color.yellow : Color.green;
        var box = GetComponent<BoxCollider>();
        if (box != null)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
