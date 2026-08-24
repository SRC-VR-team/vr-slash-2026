using UnityEngine;

/// <summary>
/// 【デバッグ専用・使い捨て】GunWeapon(#38) の当たり確認用の的。
/// Cube などに付け、レイヤーを Damageable にして使う。
/// TakeDamage が呼ばれたら Console にログを出すだけ。M1 の製品コードではない。
/// </summary>
public sealed class DebugDamageTarget : MonoBehaviour, IDamageable/* TODO(1): 実装すべき「契約」を1つ足す */
{
    [SerializeField] private bool _isConsiderEnemy = true;
    [SerializeField] private int _score = 10;
        [SerializeField] private int _exp = 10;
    [SerializeField] private float _maxHp = 100f;
    [SerializeField] private float _hp;
    private bool _isDead = false;

    private float _aliveTime = 0;
    void Start()
    {
        _hp = _maxHp ;
    }

    void Update()
    {
        _aliveTime += Time.deltaTime;
    }
    public void TakeDamage(in DamageInfo info)
    {
        if (!_isDead)
        {
            
            _hp -= info.Amount;
            
            Debug.Log($"This Enemy is {gameObject.name}!  Damage is {info.Amount},  Hit on {info.Point} Player hit it by {info.Type}");
            if(_hp <= 0)
            {
                GameManager.Instance?.ReportEnemyDefeated(new EnemyDefeatedInfo(_score,_exp,transform.position,1,_aliveTime));
                _isDead = true;
            }
            Destroy(this);

        }
    }

    public bool BuildsCombo
    {
        get
        {
            return _isConsiderEnemy;
        }
    }

    
}
