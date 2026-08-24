using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剣の斬撃“ダメージ”判定（#39）。見た目の切断(SwordCutter/#57)とは別責務。
/// VRの剣は1フレームの移動量が大きく OnTriggerEnter だとすり抜けるので、
/// 前フレームと今フレームの刃位置で掃引(スイープ)判定する。
/// PlayerRig 内に置き、他 Prefab は触らない。相手が敵か障害物かは知らない（IDamageable 越し）。
/// </summary>
public sealed class SwordWeapon : MonoBehaviour
{
    [Header("刃の2点（剣の子に空オブジェクトを置いてドラッグ）")]
    [SerializeField]
    private Transform _bladeRoot; // 刃の根元（鍔side）

    [SerializeField]
    private Transform _bladeTip; // 刃の先端

    [Header("判定設定")]
    [SerializeField]
    private float _bladeRadius = 0.04f; // 刃の太さ（掃引カプセルの半径）

    [SerializeField]
    private float _damage = 10f;

    [SerializeField]
    private LayerMask _damageableMask; // Damageable レイヤーだけを選ぶ

    [Header("スイング検出")]
    [SerializeField]
    private float _swingSpeedThreshold = 2.0f; // 刃先がこの m/s 未満のフレームは当てない

    private readonly Collider[] _hitBuf = new Collider[16];

    private Vector3 _prevTipPosition;

    private HashSet<IDamageable> _hitThisSwing;

    private bool _isActive = false;
    public WeaponKind Kind
    {
        get { return WeaponKind.Gun; }
    }

    public Transform Transform
    {
        get { return this.transform; }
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
        if (next == GamePhase.InStage)
        {
            _isActive = true;
        }
        else
        {
            _isActive = false;
            _hitThisSwing.Clear();
        }
    }

    private void Start()
    {
        _prevTipPosition = _bladeTip.position;
        _hitThisSwing = new HashSet<IDamageable>();
    }

    private void LateUpdate()
    {
        if (Time.deltaTime <= 0f)
            return;

        Vector3 direction = _bladeTip.position - _prevTipPosition;
        float speed = direction.magnitude / Time.deltaTime;
        float degreeOfDirection = Vector3.Dot(direction.normalized, _bladeTip.forward);
        bool isSwing = speed * degreeOfDirection > _swingSpeedThreshold;

        if (_isActive)
        {
            if (isSwing)
            {
                Sweep();
            }
            else
            {
                _hitThisSwing.Clear();
            }
        }

        _prevTipPosition = _bladeTip.position;
    }

    /// <summary>前フレームの刃位置～今フレームの刃位置の間を掃引して、当たった IDamageable にダメージ。</summary>
    private void Sweep()
    {
        Resolve(
            Physics.OverlapCapsuleNonAlloc(
                _bladeRoot.position,
                _bladeTip.position,
                _bladeRadius,
                _hitBuf,
                _damageableMask
            )
        );
        Resolve(
            Physics.OverlapCapsuleNonAlloc(
                _prevTipPosition,
                _bladeTip.position,
                _bladeRadius,
                _hitBuf,
                _damageableMask
            )
        );
    }

    private void Resolve(int count)
    {
        for (int i = 0; i < count; i++)
        {
            IDamageable target = _hitBuf[i].GetComponentInParent<IDamageable>();
            if (target == null || !_hitThisSwing.Add(target))
                continue;
            Vector3 point = _hitBuf[i].ClosestPoint(_bladeTip.position);
            Vector3 normal = (_bladeTip.position - point).normalized;
            target.TakeDamage(new DamageInfo(_damage, point, normal, DamageType.Sword));
            if (target.BuildsCombo)
            {
                GameManager.Instance?.ReportHitLanded(DamageType.Sword);
            }
        }
    }
}
