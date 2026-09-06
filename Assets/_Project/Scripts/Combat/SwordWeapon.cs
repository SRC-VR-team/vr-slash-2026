using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剣の斬撃“ダメージ”判定（#39）。斬断面（#57）は CutPlane として公開し、
/// 実際に切るのは倒された側（EnemyHealth）。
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

    [Header("斬断面（#57）")]
    [Tooltip("面の基準にする Transform。未設定なら刃の根元。刃と一緒に動くものを指す")]
    [SerializeField]
    private Transform _cutPlaneSource;

    [Tooltip("この軸を面の法線にする。刃の平たい面の向き（多くは Up）")]
    [SerializeField]
    private BladeAxis _cutPlaneNormalAxis = BladeAxis.Up;

    public enum BladeAxis
    {
        Up,
        Right,
        Forward,
    }

    /// <summary>
    /// いま刃が薙いでいる面（#57）。切断の見た目はこの面で決まる。
    ///
    /// ★「攻撃が来た方向」ではなく「刃が通った面」であることが重要。
    ///   前者で切ると、横に薙いでも輪切りになって軌跡と一致しない。
    /// </summary>
    public Plane CutPlane
    {
        get
        {
            Transform t = _cutPlaneSource != null ? _cutPlaneSource : _bladeRoot;
            if (t == null)
            {
                t = transform;
            }

            return new Plane(AxisOf(t, _cutPlaneNormalAxis), t.position);
        }
    }

    private static Vector3 AxisOf(Transform t, BladeAxis axis)
    {
        switch (axis)
        {
            case BladeAxis.Right:
                return t.right;

            case BladeAxis.Forward:
                return t.forward;

            default:
                return t.up;
        }
    }

    private readonly Collider[] _hitBuf = new Collider[16];

    private Vector3 _prevTipPosition;

    private HashSet<IDamageable> _hitThisSwing;

    private bool _isActive = false;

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
        //Debug.Log(isSwing);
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
        // ★1回の掃引の間は同じ面を使う。相手ごとに取り直すと、刃が動いている最中に
        //   微妙に違う面が渡り、同じ一振りで割れ方がバラつく。
        Plane cutPlane = CutPlane;

        for (int i = 0; i < count; i++)
        {
            IDamageable target = _hitBuf[i].GetComponentInParent<IDamageable>();
            if (target == null || !_hitThisSwing.Add(target))
                continue;
            Vector3 point = _hitBuf[i].ClosestPoint(_bladeTip.position);

            // Normal は「この一撃で割れる面の法線」（#57 の規約）。
            // 刃が薙いだ面をそのまま渡すので、斬った軌跡どおりに割れる。
            target.TakeDamage(new DamageInfo(_damage, point, cutPlane.normal, DamageType.Sword));
            if (target.BuildsCombo)
            {
                GameManager.Instance?.ReportHitLanded(DamageType.Sword);
            }
        }
    }
}
