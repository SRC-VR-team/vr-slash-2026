using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剣の斬撃“ダメージ”判定（#39）。斬断面（#57）は CutPlane として公開し、
/// 実際に切るのは倒された側（EnemyHealth）。
/// VRの剣は1フレームの移動量が大きく OnTriggerEnter だとすり抜けるので、
/// 前フレームと今フレームの刃位置で掃引(スイープ)判定する。
/// PlayerRig 内に置き、他 Prefab は触らない。相手が敵か障害物かは知らない（IDamageable 越し）。
/// 振りの検出もフェーズの制御も SwordSwingDetector（#150）が持ち、ここは
/// OnSwingTick / OnSwingEnded を購読するだけ。フェーズを自分で見ないので、
/// 無効中にフェーズが変わっても状態が古く残らない（#150 レビュー指摘 A2）。
/// </summary>
public sealed class SwordWeapon : MonoBehaviour
{
    [Header("刃の2点（剣の子に空オブジェクトを置いてドラッグ）")]
    [SerializeField]
    private Transform _bladeRoot; // 刃の根元（鍔side）

    [Header("判定設定")]
    [SerializeField]
    private float _bladeRadius = 0.04f; // 刃の太さ（掃引カプセルの半径）

    [SerializeField]
    private float _damage = 10f;

    [SerializeField]
    private LayerMask _damageableMask; // Damageable レイヤーだけを選ぶ

    [Header("スイング検出")]
    [SerializeField]
    private SwordSwingDetector _swingDetector; // 振りを検出する側。ここが Sweep の契機になる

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

    private HashSet<IDamageable> _hitThisSwing;

    private bool _loggedMissingDetector;

    private void Awake()
    {
        _hitThisSwing = new HashSet<IDamageable>();
    }

    private void OnEnable()
    {
        if (_swingDetector != null)
        {
            _swingDetector.OnSwingTick += HandleSwingTick;
            _swingDetector.OnSwingEnded += HandleSwingEnded;
        }
        else if (!_loggedMissingDetector)
        {
            // #150 で振りの検出を SwordSwingDetector へ移した。未設定のままだとこの剣は何にも当たらない。
            _loggedMissingDetector = true;
            Debug.LogWarning(
                "[SwordWeapon] SwordSwingDetector が未設定です。この剣は当たり判定を行いません（#150）。",
                this);
        }
    }

    private void OnDisable()
    {
        if (_swingDetector != null)
        {
            _swingDetector.OnSwingTick -= HandleSwingTick;
            _swingDetector.OnSwingEnded -= HandleSwingEnded;
        }
        // 購読を外すと OnSwingEnded を受け取れないので、振りの途中で無効化されても記録を残さない。
        _hitThisSwing.Clear();
    }

    /// <summary>振っている間、毎フレーム。刃の移動を掃引する。</summary>
    private void HandleSwingTick(SwordSwing swing)
    {
        Sweep(swing);
    }

    /// <summary>振り終わり。同じ相手に次の振りでまた当てられるよう、記録を消す。</summary>
    private void HandleSwingEnded()
    {
        _hitThisSwing.Clear();
    }

    /// <summary>1フレーム分の刃の移動を掃引して、当たった IDamageable にダメージ。</summary>
    private void Sweep(in SwordSwing swing)
    {
        Resolve(
            Physics.OverlapCapsuleNonAlloc(
                swing.RootPosition,
                swing.TipPosition,
                _bladeRadius,
                _hitBuf,
                _damageableMask
            ),
            swing.TipPosition
        );
        Resolve(
            Physics.OverlapCapsuleNonAlloc(
                swing.PreviousTipPosition,
                swing.TipPosition,
                _bladeRadius,
                _hitBuf,
                _damageableMask
            ),
            swing.TipPosition
        );
    }

    private void Resolve(int count, Vector3 tipPosition)
    {
        // ★1回の掃引の間は同じ面を使う。相手ごとに取り直すと、刃が動いている最中に
        //   微妙に違う面が渡り、同じ一振りで割れ方がバラつく。
        Plane cutPlane = CutPlane;

        for (int i = 0; i < count; i++)
        {
            IDamageable target = _hitBuf[i].GetComponentInParent<IDamageable>();
            if (target == null || !_hitThisSwing.Add(target))
                continue;
            Vector3 point = _hitBuf[i].ClosestPoint(tipPosition);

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
