using System.Collections.Generic;
using UnityEngine;

public sealed class ShotgunVerificationTarget : MonoBehaviour, IDamageable
{
    [SerializeField] private float _maxHp = 10000f;

    private float _hp;
    private int _hitCount;
    private float _damageSum;
    private readonly List<Vector3> _hitPoints = new List<Vector3>();

    public bool BuildsCombo => true;
    public int HitCount => _hitCount;
    public float DamageSum => _damageSum;
    public IReadOnlyList<Vector3> HitPoints => _hitPoints;

    private void Awake() => ResetTarget();

    public void TakeDamage(in DamageInfo info)
    {
        _hitCount++;
        _damageSum += info.Amount;
        _hitPoints.Add(info.Point);
        _hp = Mathf.Max(0f, _hp - info.Amount);
    }

    public void ResetTarget()
    {
        _hp = _maxHp;
        _hitCount = 0;
        _damageSum = 0f;
        _hitPoints.Clear();
    }
}
