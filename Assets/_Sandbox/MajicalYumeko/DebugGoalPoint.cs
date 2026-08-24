using UnityEngine;

/// <summary>
/// 【Sandbox 専用】#34 の StageGoal の代役。船が通過したら「ゴールに着いた」と報告する。
///
/// ★相手が船かどうかを判定しない。本番はレイヤーで絞る設計なので、
///   ここで型やタグを見ると Player 担当への依存が生まれる。
/// </summary>
public sealed class DebugGoalPoint : MonoBehaviour
{
    [Header("このゴールが属するステージ番号")]
    [SerializeField]
    private int _stageId = 1;

    [Header("最終ステージのゴールか（true なら Cleared、false なら Intermission へ）")]
    [SerializeField]
    private bool _isFinalStage;

    // Collider は複数フレームにわたって重なるうえ、船の Collider が複数あると
    // OnTriggerEnter が何度も来る。PhaseManager 側のガードと二重防御にする（#34）。
    private bool _fired;

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>
    /// Sandbox 専用の都合。InStage に入り直したら、もう一度踏めるようにする。
    /// 本番はチャンクごと作り直されるので、この復帰処理は要らない（#60）。
    /// </summary>
    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.InStage)
        {
            _fired = false;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_fired)
        {
            return;
        }

        _fired = true;

        // ★報告するのは「事実」だけ。どのフェーズになるかは PhaseManager が決める。
        Debug.Log($"[Goal] 通過: stageId={_stageId} isFinalStage={_isFinalStage}");
        GameManager.Instance?.ReportGoalReached(_stageId, _isFinalStage);
    }

    private void OnDrawGizmos()
    {
        // 位置調整のための可視化（#34 が「Gizmo で必ず可視化する」と定めている）。
        Gizmos.color = _isFinalStage ? Color.yellow : Color.cyan;
        var box = GetComponent<BoxCollider>();
        if (box != null)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
