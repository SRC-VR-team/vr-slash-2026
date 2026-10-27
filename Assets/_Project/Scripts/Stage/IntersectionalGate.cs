using UnityEngine;

/// <summary>
/// Tube の扉。自分のチャンクのステージが終わり、次のステージが始まったときに開く。
///
/// ★チャンクは先読みで2つ先まで生成されている（StageStreamer）。
///   「Intermission → InStage」だけで開くと、まだ着いていない先の Tube の扉まで一緒に開き、
///   着いたときには開きっぱなしになる。stageId で自分の番かを確かめる。
/// </summary>
public class IntersectionalGate : MonoBehaviour
{
    [SerializeField]
    private Animator _animator;

    [SerializeField]
    private string _triggerName = "StartStage";

    [Header("どのステージの Tube か（生成時に配られる。0 はシーン直置きとみなし、毎回開く）")]
    [SerializeField]
    private int _stageId;

    /// <summary>#60 の Streamer が SetActive の直前に呼ぶ。Inspector では設定しない。</summary>
    public void AssignStageId(int stageId)
    {
        _stageId = stageId;
    }

    private void Awake()
    {
        _animator = GetComponentInParent<Animator>();
    }

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (prev != GamePhase.Intermission || next != GamePhase.InStage)
        {
            return;
        }

        // PhaseManager は StageId を進めてから InStage にするので、ここで読むのは次のステージの番号。
        int nextStageId = GameManager.Instance != null ? GameManager.Instance.StageId : 0;
        if (_stageId != 0 && nextStageId != _stageId + 1)
        {
            return;
        }

        Open();
    }

    private void Open()
    {
        if (_animator == null)
        {
            Debug.Log("Animatorが見つかりません。");
            return;
        }

        _animator.SetTrigger(_triggerName);
        GameManager.Instance?.RequestSe(SeId.GateOpen, transform.position);
    }
}
