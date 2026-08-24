using UnityEngine;

/// <summary>
/// 【デバッグ専用・使い捨て】武器の当たり確認とコンボ／スコアの観察用の的（#38 #39 #58）。
/// Cube などに付け、レイヤーを Damageable にして使う。M1 の製品コードではない。
///
/// ★このクラスは計算をしない。
///   ・コンボ加算（ReportHitLanded）を呼ぶのは<b>武器</b>。敵側からは呼ばない（ComboSystem のコメント）
///   ・スコア倍率を掛けるのは<b>ScoreSystem 1箇所だけ</b>。ここでは素点をそのまま報告する
///   ここで同じ計算をすると、コンボが2倍・スコアが1.44倍になる。
/// </summary>
public sealed class DebugDamageTarget : MonoBehaviour, IDamageable
{
    [Header("この的をコンボに数えるか（敵=true / 障害物=false）")]
    [SerializeField]
    private bool _isConsiderEnemy = true;

    [Header("撃破時に報告する素点。倍率は ScoreSystem が掛ける")]
    [SerializeField]
    private int _baseScore = 10;

    [SerializeField]
    private int _exp = 10;

    [SerializeField]
    private float _maxHp = 10f;

    [Header("倒された直後に全回復して撃ち続けられるようにする（コンボ検証用）")]
    [SerializeField]
    private bool _reviveOnDeath = true;

    [SerializeField]
    private float _hp;

    private float _aliveTime;

    private void Start()
    {
        _hp = _maxHp;
    }

    private void Update()
    {
        _aliveTime += Time.deltaTime;
    }

    public void TakeDamage(in DamageInfo info)
    {
        if (_hp <= 0f)
        {
            return;
        }

        _hp -= info.Amount;

        // 今のコンボ状態は GameManager から読むだけ（自分では持たない・数えない）。
        int combo = GameManager.Instance != null ? GameManager.Instance.Combo : 0;
        float multiplier = GameManager.Instance != null ? GameManager.Instance.ScoreMultiplier : 1f;

        Debug.Log(
            $"[{gameObject.name}] {info.Type} で {info.Amount} ダメージ / 残りHP {_hp:0.#}"
                + $"  ｜ {combo} コンボ・倍率 x{multiplier:0.0}"
                + $" → 撃破時の加点は {Mathf.RoundToInt(_baseScore * multiplier)}（素点 {_baseScore}）"
        );

        if (_hp > 0f)
        {
            return;
        }

        // 撃破。渡すのは素点。倍率は ScoreSystem が掛ける。
        GameManager.Instance?.ReportEnemyDefeated(
            new EnemyDefeatedInfo(_baseScore, _exp, transform.position, 1, _aliveTime)
        );

        int score = GameManager.Instance != null ? GameManager.Instance.Score : 0;
        Debug.Log($"[{gameObject.name}] 撃破！ 現在のスコア {score}");

        if (_reviveOnDeath)
        {
            _hp = _maxHp;
            _aliveTime = 0f;
        }
    }

    public bool BuildsCombo => _isConsiderEnemy;
}
