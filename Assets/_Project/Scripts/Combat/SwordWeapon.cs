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

    [Header("モジュール")]
    [SerializeField]
    private WeaponModuleHost _host; // 装着モジュールの持ち主（#51）。無くても基本斬撃は動く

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
    /// 刃の平たい面（#57）。★切断には、まず <see cref="SweptPlane"/>（実際に刃が通った面）を使い、
    /// これは刃がほとんど動いていない（突きなど）ときの代わりにだけ使う。
    ///
    /// ★_cutPlaneNormalAxis は「刃の平たい面の法線」になる軸を選ぶこと。
    ///   刃の長さ方向の軸（PlayerRig の Root では Up）を選ぶと、刃に垂直な面で切れてしまう。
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

    /// <summary>
    /// いま刃が実際に通った面（#57）。刃（根元 → 刃先）と刃先の速度が張る面。切断の見た目はこの面で決まる。
    ///
    /// ★「攻撃が来た方向」でも「刃の向き」でもなく「刃が通った軌跡」であることが重要。
    ///   刃の向きだけで決めると、手首をひねって振ったときに軌跡と違う向きで割れる。
    /// ★TipVelocity は SwordSwingDetector が船の移動を除いて測っているので、船の速さは混ざらない。
    /// </summary>
    private Plane SweptPlane(in SwordSwing swing)
    {
        Vector3 normal = Vector3.Cross(swing.BladeDirection, swing.TipVelocity);
        if (normal.sqrMagnitude < 0.0001f)
        {
            return CutPlane; // ほとんど動いていない（突きなど）。刃の平たい面で代用する
        }

        return new Plane(normal.normalized, swing.RootPosition);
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
    private int _swingId;
    private float _swingDamage;

    private bool _loggedMissingDetector;

    private static readonly List<IWeaponModule> _noModules = new List<IWeaponModule>();
    public IReadOnlyList<IWeaponModule> Modules => _host != null ? _host.Modules : _noModules;

    /// <summary>同じ振りで新しく命中した標的ごとに1回。</summary>
    public event System.Action<SwordHit> OnHitLanded;

    private void Awake()
    {
        _hitThisSwing = new HashSet<IDamageable>();
    }

    private void OnEnable()
    {
        if (_swingDetector != null)
        {
            _swingDetector.OnSwingStarted += HandleSwingStarted;
            _swingDetector.OnSwingTick += HandleSwingTick;
            _swingDetector.OnSwingEnded += HandleSwingEnded;
        }
        else if (!_loggedMissingDetector)
        {
            // #150 で振りの検出を SwordSwingDetector へ移した。未設定のままだとこの剣は何にも当たらない。
            _loggedMissingDetector = true;
            Debug.LogWarning(
                "[SwordWeapon] SwordSwingDetector が未設定です。この剣は当たり判定を行いません（#150）。",
                this
            );
        }
    }

    private void OnDisable()
    {
        if (_swingDetector != null)
        {
            _swingDetector.OnSwingStarted -= HandleSwingStarted;
            _swingDetector.OnSwingTick -= HandleSwingTick;
            _swingDetector.OnSwingEnded -= HandleSwingEnded;
        }
        // 購読を外すと OnSwingEnded を受け取れないので、振りの途中で無効化されても記録を残さない。
        _hitThisSwing?.Clear();
        _swingDamage = _damage;
    }

    private void HandleSwingStarted(SwordSwing swing)
    {
        _swingId++;
        _swingDamage = _damage;
        foreach (IWeaponModule module in Modules)
        {
            if (module is IWeaponBaseDamageOverride damageOverride)
            {
                damageOverride.OverrideBaseDamage(ref _swingDamage);
            }
        }
        foreach (IWeaponModule module in Modules)
        {
            module.ModifyDamage(ref _swingDamage);
        }

        Vector3 direction = swing.BladeDirection;
        if (direction.sqrMagnitude <= 0.000001f)
        {
            direction = swing.TipVelocity;
        }
        if (direction.sqrMagnitude <= 0.000001f)
        {
            direction = transform.forward;
        }

        FireContext context = new FireContext(
            swing.RootPosition,
            direction.normalized,
            _swingDamage,
            swing.TipVelocity,
            SweptPlane(swing).normal
        );
        foreach (IWeaponModule module in Modules)
        {
            module.OnSwing(context);
        }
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
            swing
        );
        Resolve(
            Physics.OverlapCapsuleNonAlloc(
                swing.PreviousTipPosition,
                swing.TipPosition,
                _bladeRadius,
                _hitBuf,
                _damageableMask
            ),
            swing
        );
    }

    private void Resolve(int count, in SwordSwing swing)
    {
        // ★1回の掃引の間は同じ面を使う。相手ごとに取り直すと、刃が動いている最中に
        //   微妙に違う面が渡り、同じ一振りで割れ方がバラつく。
        Plane cutPlane = SweptPlane(swing);

        for (int i = 0; i < count; i++)
        {
            Collider collider = _hitBuf[i];
            IDamageable target = collider.GetComponentInParent<IDamageable>();
            if (target == null || !_hitThisSwing.Add(target))
                continue;
            Vector3 point = collider.ClosestPoint(swing.TipPosition);
            Vector3 targetCenter = collider.bounds.center;
            Vector3 nearSurfacePoint = FindNearSurfacePoint(
                collider,
                swing.RootPosition,
                targetCenter
            );
            SwordHit hit = new SwordHit(
                point,
                targetCenter,
                nearSurfacePoint,
                target,
                _swingId,
                swing
            );

            // Normal は「この一撃で割れる面の法線」（#57 の規約）。
            // 刃が薙いだ面をそのまま渡すので、斬った軌跡どおりに割れる。
            target.TakeDamage(
                new DamageInfo(
                    _swingDamage,
                    point,
                    cutPlane.normal,
                    DamageType.Sword,
                    DamageSource.SwordSlash
                )
            );
            OnHitLanded?.Invoke(hit);
            if (target.BuildsCombo)
            {
                GameManager.Instance?.ReportHitLanded(DamageType.Sword);
            }
            foreach (IWeaponModule module in Modules)
            {
                module.OnHit(
                    new HitContext(
                        point,
                        cutPlane.normal,
                        target,
                        _swingDamage,
                        WeaponKind.Sword,
                        ShotKind.Hitscan
                    )
                );
            }
        }
    }

    private static Vector3 FindNearSurfacePoint(
        Collider collider,
        Vector3 bladeRoot,
        Vector3 targetCenter
    )
    {
        Vector3 toCenter = targetCenter - bladeRoot;
        if (toCenter.sqrMagnitude > 0.000001f)
        {
            Ray ray = new Ray(bladeRoot, toCenter.normalized);
            if (collider.Raycast(ray, out RaycastHit rayHit, toCenter.magnitude + 0.5f))
                return rayHit.point;
        }

        return collider.ClosestPoint(bladeRoot);
    }
}
