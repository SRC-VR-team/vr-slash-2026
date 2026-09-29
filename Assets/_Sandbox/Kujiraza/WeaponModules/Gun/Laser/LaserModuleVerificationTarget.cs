using UnityEngine;

public sealed class LaserModuleVerificationTarget : MonoBehaviour, IDamageable
{
    [SerializeField]
    private float _maxHp = 100f;

    private float _hp;
    private int _hitCount;

    public int HitCount => _hitCount;

    public bool BuildsCombo => false;

    private void Awake()
    {
        _hp = _maxHp;
    }

    public void TakeDamage(in DamageInfo info)
    {
        if (_hp <= 0f)
        {
            return;
        }

        _hp -= info.Amount;
        _hitCount++;
        Debug.Log($"[LaserVerification] {name} hit={_hitCount} hp={_hp:0.##}", this);
    }
}
