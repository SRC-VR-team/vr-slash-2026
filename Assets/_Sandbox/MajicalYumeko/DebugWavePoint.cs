using UnityEngine;

public class DebugWavePoint : MonoBehaviour
{
    [SerializeField]
    private int _waveId=1;

    [SerializeField]
    private LayerMask _playerMask;

    private bool _fired = false;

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
        if(next == GamePhase.InStage)
        {
            _fired = false;
        }
    }
    private void OnTriggerEnter(Collider other)
    {
        if (!_fired)
        {
            Debug.Log($"Wave{_waveId}に入ります。敵を生成します");
            GameManager.Instance?.ReportWaveTriggerCrossed(_waveId);
            _fired = true;
        }
    }
}

