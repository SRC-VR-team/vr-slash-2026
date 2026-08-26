using UnityEngine;

/// <summary>
/// 【Sandbox 専用・製品には載せない】#47 の遷移表を手で撃って確かめるドライバ。
///
/// 使い方: シーンに GameSystem.prefab と、このスクリプトを付けた空の GameObject を置くだけ。
///         PlayerRig も Stage も敵も要らない（＝「GameSystem 単体で遷移が回る」の検証）。
///
/// キーはすべて「いつでも撃てる」。撃てるのに何も起きないこと（＝表に無い遷移が起きないこと）も
/// このドライバで確認する。
/// </summary>
public sealed class SandboxPhaseDriver : MonoBehaviour
{
    /// <summary>
    /// キー 7 で適用する強化（#51 の装着テスト用）。Laser.asset などをドラッグする。
    /// 本来 UI(#50) が選ぶものを、代わりにキーで撃つ。経路は本番と同じ
    /// GameManager → UpgradeSystem → OnUpgradeApplied → WeaponModuleHost を通る。
    /// </summary>
    [SerializeField]
    private UpgradeData _testUpgrade;

    /// <summary>
    /// キー 0 で計測値を出すため（#64）。GameManager は Stats を公開していないので直接見る。
    /// 未設定ならシーンから探すので、挿し忘れても動く。
    /// </summary>
    [SerializeField]
    private DifficultySystem _difficultySystem;

    private void Start()
    {
        if (_difficultySystem == null)
        {
            _difficultySystem = FindAnyObjectByType<DifficultySystem>();
        }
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
        Debug.Log($"[Phase] {prev} → {next}");
    }

    private void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null)
        {
            return;
        }

        // 1 … Title → InStage(1)
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            gm.RequestStartGame();
        }

        // 2 … ゴール到達（最終ステージではない）→ Intermission
        if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            gm.ReportGoalReached(gm.StageId, false);
        }

        // 3 … ゴール到達（最終ステージ）→ Cleared
        if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            gm.ReportGoalReached(gm.StageId, true);
        }

        // 4 … 致死ダメージ → HpSystem.OnPlayerDead → GameOver
        if (Input.GetKeyDown(KeyCode.Alpha4))
        {
            gm.ReportPlayerDamaged(9999f);
        }

        // 5 … 強化選択を1回消費（スキップ扱い）→ 0 になれば Intermission → InStage(次)
        if (Input.GetKeyDown(KeyCode.Alpha5))
        {
            gm.RequestSkipUpgrade();
        }

        // 6 … Passthrough / GameOver → Title
        if (Input.GetKeyDown(KeyCode.Alpha6))
        {
            gm.RequestReturnToTitle();
        }

        // 7 … _testUpgrade を適用（#51 の装着テスト。強化選択UI(#50) の代役）
        if (Input.GetKeyDown(KeyCode.Alpha7))
        {
            if (_testUpgrade == null)
            {
                Debug.LogWarning("[SandboxPhaseDriver] _testUpgrade が未設定です。");
            }
            else
            {
                gm.RequestUpgrade(_testUpgrade);
                Debug.Log($"[Upgrade] {_testUpgrade.displayName} を適用（target={_testUpgrade.target} socket={_testUpgrade.socketName}）");
            }
        }

        // K … 生きている敵を全部倒す（#64 の「全部倒した」パターン用）
        //     ★FindObjectsOfType が返すのはその瞬間のスナップショット（ただの配列）なので、
        //       中で Destroy されても回している最中に壊れない。
        //       EnemySpawner._alive のような List を直接回すと Remove で例外になる。
        if (Input.GetKeyDown(KeyCode.K))
        {
            EnemyHealth[] enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
            foreach (EnemyHealth e in enemies)
            {
                Vector3 point = e.transform.position;
                Vector3 normal = (transform.position - point).normalized;
                e.TakeDamage(new DamageInfo(9999f, point, normal, DamageType.Gun));
            }

            Debug.Log($"[Kill] {enemies.Length} 体に致死ダメージ → AliveEnemies={gm.AliveEnemies}");
        }

        // 8 … 微小ダメージ（#64 の DamageTakenCount を増やす用。死なせずに被弾回数だけ稼ぐ）
        //     ★HpSystem に 0.5 秒の無敵時間があるので、連打しても 1 回しか通らない。
        //       難易度を下げるには _manyHits(=3) 回ぶん、間隔を空けて押すこと。
        if (Input.GetKeyDown(KeyCode.Alpha8))
        {
            gm.ReportPlayerDamaged(0.1f);
            Debug.Log($"[Damage] 0.1 を報告 → Hp={gm.Hp:0.##}（通らなければ無敵時間 or InStage 以外）");
        }

        // 9 … Exp を足す（レベルアップさせて PendingUpgradeChoices を増やす用）
        if (Input.GetKeyDown(KeyCode.Alpha9))
        {
            gm.ReportEnemyDefeated(new EnemyDefeatedInfo(100, 100, Vector3.zero, 0, 1f));
        }

        // 0 … 現在の状態を表示
        if (Input.GetKeyDown(KeyCode.Alpha0))
        {
            Debug.Log(
                $"[State] Phase={gm.Phase} StageId={gm.StageId} "
                    + $"Pending={gm.PendingUpgradeChoices} Level={gm.Level} Exp={gm.Exp} Hp={gm.Hp:0.##}"
            );

            // #64 の計測値。Evaluate がどの条件で ±1 したかを数字で追える。
            if (_difficultySystem == null)
            {
                Debug.Log($"[Diff] Difficulty={gm.Difficulty} Alive={gm.AliveEnemies}（DifficultySystem 未検出）");
            }
            else
            {
                StageStats s = _difficultySystem.Stats;
                Debug.Log(
                    $"[Diff] Difficulty={gm.Difficulty} Alive={gm.AliveEnemies}\n"
                        + $"  Spawned={s.SpawnedCount} Defeated={s.DefeatedCount} KillRatio={s.KillRatio:0.00}"
                        + $"（>=0.95 で +1 / <=0.5 で -1）\n"
                        + $"  AvgAliveSeconds={s.AvgAliveSeconds:0.00}（<=6 で +1・0 は除外）\n"
                        + $"  PeakAlive={s.PeakAlive}（>=12 で -1）"
                        + $"  DamageTaken={s.DamageTakenCount}（0 で +1 / >=3 で -1）"
                );
            }
        }
    }
}
