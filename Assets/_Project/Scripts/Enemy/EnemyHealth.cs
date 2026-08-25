using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 敵1体の HP と死亡（#36）。<b>事実を報告するだけで、進行の解釈はしない。</b>
/// 加点するかどうかはフェーズ次第だが、その判断は受け手（ScoreSystem / LevelSystem・#55）が持つ。
/// ここでフェーズを見ると、同じ判断が2箇所に分かれる。
///
/// 消え方が2通りあることに注意：
///   Die()              … プレイヤーが倒した。ReportEnemyDefeated を呼ぶ
///   DespawnSilently()  … 倒していない敵の掃除（#43 の DespawnAll）。加点しない
/// </summary>
public sealed class EnemyHealth : MonoBehaviour, IDamageable, IThreat
{
    [Header("この敵の数値（HP / スコア / Exp など）")]
    [SerializeField]
    private EnemyData _data;

    [Header("攻撃予兆の判定に使う（#98）")]
    [SerializeField]
    private EnemyBrain _brain;

    private EnemySpawner _spawner;

    private float _hp;
    private int _waveId;
    private float _spawnedAt;

    // Destroy はフレーム終わりまで効かないので、同じフレームの追加ヒット
    // （貫通弾・複数ペレット）で Die() が二重に走らないよう自分で落とす。
    private bool _isAlive = true;

    private void Awake()
    {
        _spawnedAt = Time.time;
        ThreatRegistry.Register(this);

        if (_data == null)
        {
            Debug.LogWarning(
                $"[EnemyHealth] {name} に EnemyData が未設定です。HP 0 で生成されます。",
                this
            );
        }
    }

    private void OnDestroy()
    {
        ThreatRegistry.Unregister(this);
    }

    private void Start()
    {
        _hp = _data != null ? _data.Hp : 0f;
    }

    public void TakeDamage(in DamageInfo info)
    {
        if (!_isAlive)
        {
            return;
        }

        _hp -= info.Amount;

        if (_hp <= 0f)
        {
            Die();
        }
    }

    /// <summary>敵はコンボに数える（障害物 #59 とプレイヤー #41 は false）。</summary>
    public bool BuildsCombo => true;

    public Vector3 Position => transform.position;

    /// <summary>攻撃の構え中か。EnemyBrain の状態をそのまま見る（#98）。</summary>
    public bool IsTelegraphing => _brain != null && _brain.State == EnemyBrain.EnemyState.Attack;

    /// <summary>プレイヤーが倒した。AliveSeconds は難易度調整の指標になる（#64）。</summary>
    private void Die()
    {
        _isAlive = false;

        int score = _data != null ? _data.Score : 0;
        int exp = _data != null ? _data.Exp : 0;
        float aliveSeconds = Time.time - _spawnedAt;

        GameManager.Instance?.ReportEnemyDefeated(
            new EnemyDefeatedInfo(score, exp, transform.position, _waveId, aliveSeconds)
        );
        _spawner?.NotifyDead(this, _waveId);
        Destroy(gameObject);
    }

    /// <summary>
    /// 倒していない敵の掃除（#43 の DespawnAll から呼ぶ）。
    /// <b>Die() を通さない。</b>通すと倒していない敵で加点される。
    /// </summary>
    public void DespawnSilently()
    {
        _isAlive = false;
        Destroy(gameObject);
    }

    public void Bind(EnemySpawner spawn, int waveId)
    {
        _waveId = waveId;
        _spawner = spawn;
    }
}
