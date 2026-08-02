using System;
using UnityEngine;

/// <summary>
/// ウェーブの発生と全滅を状態として持つ。<b>フェーズではない</b>。
/// InStage の中に「移動中」「戦闘中」の区別は作らない（船は止まらず、移動と戦闘は常に同時）。
/// </summary>
public sealed class WaveSystem : MonoBehaviour, IGameStateResettable
{
    [SerializeField]
    private PhaseManager _phaseManager;

    public static event Action<int> OnWaveStarted;

    public static event Action<int> OnWaveCleared;

    public static event Action<int> OnAliveCountChanged;

    /// <summary>直近に発生したウェーブ。</summary>
    public int WaveId { get; private set; }

    public int AliveEnemies { get; private set; }

    /// <summary>
    /// Stage の増援ラインを船が通過した。
    /// InStage 以外（Intermission / Cleared）では無視する。
    /// ゴール到達直後に増援ラインを跨いでも湧かせないため。
    /// </summary>
    public void ReportTriggerCrossed(int waveId)
    {
        if (_phaseManager != null && _phaseManager.Phase != GamePhase.InStage)
        {
            return;
        }

        WaveId = waveId;
        OnWaveStarted?.Invoke(waveId);
    }

    /// <summary>Enemy が湧かせた体数の報告。残存数に足す。</summary>
    public void ReportEnemiesSpawned(int count)
    {
        if (count <= 0)
        {
            return;
        }

        AliveEnemies += count;
        OnAliveCountChanged?.Invoke(AliveEnemies);
    }

    /// <summary>そのウェーブを全滅させた。<b>加点・演出のためだけの報告で、進行には影響しない。</b></summary>
    public void ReportWaveCleared(int waveId)
    {
        AliveEnemies = 0;
        OnAliveCountChanged?.Invoke(AliveEnemies);
        OnWaveCleared?.Invoke(waveId);
    }

    public void ResetStage()
    {
        WaveId = 0;
        AliveEnemies = 0;
        OnAliveCountChanged?.Invoke(AliveEnemies);
    }

    public void ResetSession()
    {
        ResetStage();
    }

    private void Awake()
    {
        if (_phaseManager == null)
        {
            _phaseManager =
                GetComponentInParent<GameManager>() != null
                    ? GetComponentInParent<GameManager>().GetComponentInChildren<PhaseManager>(true)
                    : null;
        }
    }
}
