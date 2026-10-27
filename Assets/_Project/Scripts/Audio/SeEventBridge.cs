using UnityEngine;

/// <summary>
/// すでにゲーム側にイベントがある出来事を、SE に繋ぐ（#85〜#88）。AudioManager に SePlayer と並べて置く。
///
/// ★イベントがあるものはここで購読し、ゲーム側のコードには手を入れない。
///   イベントが無いもの（銃弾ヒット・UI など）だけ、呼ぶ側で GameManager.RequestSe を使う。
/// </summary>
public sealed class SeEventBridge : MonoBehaviour
{
    [Tooltip("未設定なら同じ GameObject から探す")]
    [SerializeField]
    private SePlayer _player;

    private void Awake()
    {
        if (_player == null)
        {
            _player = GetComponent<SePlayer>();
        }
    }

    private void OnEnable()
    {
        // ★OnDamageApplied は「実際に HP が減ったとき」だけ飛ぶ。無敵時間中の被弾では鳴らない。
        HpSystem.OnDamageApplied += HandleDamageApplied;
        DrainModule.Activated += HandleDrainActivated;
        SwordExplosionModule.Exploded += HandleSwordExploded;
        WaveSystem.OnWaveStarted += HandleWaveStarted;
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        HpSystem.OnDamageApplied -= HandleDamageApplied;
        DrainModule.Activated -= HandleDrainActivated;
        SwordExplosionModule.Exploded -= HandleSwordExploded;
        WaveSystem.OnWaveStarted -= HandleWaveStarted;
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void HandleWaveStarted(int waveId)
    {
        Play(SeRequest.OneShot2D(SeId.WaveAlarm));
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        // ★クリア・ゲームオーバーは InStage から入ったときだけ鳴らす（遷移表の契機と一致させる）。
        if (prev != GamePhase.InStage)
        {
            return;
        }

        switch (next)
        {
            case GamePhase.Intermission:
                Play(SeRequest.OneShot2D(SeId.StageClear));
                break;

            case GamePhase.Cleared:
                Play(SeRequest.OneShot2D(SeId.StageClearFinal));
                break;

            case GamePhase.GameOver:
                Play(SeRequest.OneShot2D(SeId.GameOver));
                break;
        }
    }

    private void HandleDamageApplied(float amount)
    {
        Play(SeRequest.OneShot2D(SeId.PlayerDamaged));
    }

    private void HandleDrainActivated(float amount)
    {
        Play(SeRequest.OneShot2D(SeId.DrainSuccess));
    }

    private void HandleSwordExploded(Vector3 point, float radius)
    {
        Play(SeRequest.OneShotAt(SeId.Explosion, point));
    }

    private void Play(SeRequest request)
    {
        if (_player != null)
        {
            _player.Handle(request);
        }
    }
}
