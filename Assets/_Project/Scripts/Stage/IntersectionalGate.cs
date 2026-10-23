using UnityEngine;

public class IntersectionalGate : MonoBehaviour
{
    [SerializeField]
    private Animator _animator;

    [SerializeField]
    private string _triggerName = "StartStage";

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
        if (prev == GamePhase.Intermission && next == GamePhase.InStage)
        {
            Open();
        }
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
