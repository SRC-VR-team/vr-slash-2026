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

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>
    /// InStage を抜けたら残存数を 0 にする。
    /// EnemySpawner が同じタイミングで DespawnAll するので、実際に敵は居なくなる（#43）。
    /// </summary>
    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (prev == GamePhase.InStage)
        {
            SetAliveEnemies(0);
        }
    }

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

        SetAliveEnemies(AliveEnemies + count);
    }

    /// <summary>
    /// 敵が1体倒された。残存数を1つ減らす。
    /// <b>ウェーブ単位の残数を数えるのは EnemySpawner（#43）で、ここが持つのは表示用の全体数だけ。</b>
    /// </summary>
    public void ReportEnemyDefeated(in EnemyDefeatedInfo info)
    {
        SetAliveEnemies(AliveEnemies - 1);
    }

    /// <summary>
    /// そのウェーブを全滅させた。<b>加点・演出のためだけの報告で、進行には影響しない。</b>
    ///
    /// ★ここで AliveEnemies を 0 にしてはいけない。
    /// 前のウェーブを全滅させても次のウェーブの敵は生きているので、全体数とは無関係。
    /// 減らすのは ReportEnemyDefeated（1体ずつ）だけ。
    /// </summary>
    public void ReportWaveCleared(int waveId)
    {
        OnWaveCleared?.Invoke(waveId);
    }

    public void ResetStage()
    {
        WaveId = 0;
        SetAliveEnemies(0);
    }

    public void ResetSession()
    {
        ResetStage();
    }

    /// <summary>
    /// AliveEnemies を書き換える<b>唯一の場所</b>。増える・減る・0 に戻すのすべてがここを通るので、
    /// 「値が変わったのにイベントが飛ばない」が構造的に起こらない。
    /// このクラスの中でも AliveEnemies への直接代入・++ ・-- はしないこと。
    /// </summary>
    private void SetAliveEnemies(int value)
    {
        int clamped = Mathf.Max(0, value);
        if (AliveEnemies == clamped)
        {
            return;
        }

        AliveEnemies = clamped;
        OnAliveCountChanged?.Invoke(AliveEnemies);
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
