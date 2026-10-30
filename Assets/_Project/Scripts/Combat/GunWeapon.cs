using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 銃の射撃判定。入力(#37)を読み、発射レートに従って撃つ。
/// 撃つ「弾の内容」は装着モジュール(#51)が ShotSpec としてリストに足し、ここは Kind ごとに実行するだけ。
/// 相手が敵か障害物かは知らない（タグ分岐しない）。PlayerRig 内に置き、他 Prefab は触らない。
/// </summary>
public sealed class GunWeapon : MonoBehaviour, IShotHitReceiver
{
    [Header("参照（同 Prefab 内・ドラッグ）")]
    [SerializeField]
    private Transform _muzzle; // 銃口。ここから前方(+Z)へ撃つ

    [SerializeField]
    private PlayerInput _input; // #37 の入力窓口。OVRInput は直接読まない

    [SerializeField]
    private WeaponModuleHost _host; // 装着モジュールの持ち主（#51）。無くても基本射撃は動く

    [SerializeField]
    private GameObject _triggerAnimationRoot;

    [SerializeField]
    private AnimationClip _triggerAnimationClip;

    private float _triggerAnimationTime = -1f;

    [Header("エフェクト Prefab（_Project の本番アセット）")]
    [Tooltip("爆発エフェクトの Prefab。未設定なら演出だけスキップし、ダメージはそのまま通す")]
    [SerializeField]
    private GunExplosionEffect _explosionEffectPrefab;

    [Tooltip("レーザーエフェクトの Prefab。未設定なら演出だけスキップし、ダメージはそのまま通す")]
    [SerializeField]
    private GunLaserEffect _laserEffectPrefab;

    [Tooltip("伝播雷撃エフェクトの Prefab。未設定なら演出だけスキップし、ダメージはそのまま通す")]
    [SerializeField]
    private ChainLightningEffect _chainLightningEffectPrefab;

    [Tooltip("銃口の発射エフェクトの Prefab。未設定なら演出だけスキップし、射撃はそのまま通す")]
    [SerializeField]
    private GunMuzzleEffect _muzzleEffectPrefab;

    [Tooltip(
        "ホーミング弾の軌跡エフェクトの Prefab。未設定なら演出だけスキップし、ホーミング弾はそのまま飛ぶ"
    )]
    [SerializeField]
    private HomingLaserEffect _homingLaserEffectPrefab;

    [Tooltip(
        "ショットガンの銃口エフェクト Prefab。未設定なら演出だけスキップし、射撃はそのまま通す"
    )]
    [SerializeField]
    private ShotgunMuzzleEffect _shotgunMuzzleEffectPrefab;

    [Tooltip(
        "敵被弾エフェクト（E-4）の Prefab。爆発・雷撃以外の命中で再生する。未設定なら演出だけスキップし、ダメージはそのまま通す"
    )]
    [SerializeField]
    private EnemyHitEffect _hitEffectPrefab;

    [Header("設定")]
    [SerializeField]
    private WeaponStats _stats; // 攻撃パラメータ（構造体）

    [SerializeField]
    private LayerMask _damageableMask; // ★Inspector で Damageable レイヤーだけを選ぶ

    [Header("狙いを示すビーム（InStage の間だけ出る）")]
    [Tooltip("銃口から前方へ伸びる線。実機では発砲音も弾道も無いので、これが唯一の手がかりになる")]
    [SerializeField]
    private LineRenderer _beam;

    [SerializeField]
    private Color _beamColor = new Color(0.4f, 0.85f, 1f, 0.6f);

    [Tooltip("敵に当たっているときの色。当たり判定が通っているかを色で見分ける")]
    [SerializeField]
    private Color _beamHitColor = new Color(1f, 0.3f, 0.2f, 0.9f);

    [Tooltip("連続押し込みをした時にオーバーヒートまでの時間")]
    [SerializeField]
    private float _timeToOverHeat = 8f;

    [Tooltip("オーバーヒートから回復するまでの時間")]
    [SerializeField]
    private float _timeToRecoverOverHeat = 5f;

    [Tooltip("テスト用に丸いUIでも作ってみたらいかがなのでしょうかオホホホホ")]
    [SerializeField]
    private Image _roundImage;

    private float _percentageOfOverHeat;

    private bool _isOverHeat = false;

    // 発射レート制限に使う。次に撃てる時刻。
    private float _nextFireTime;
    private bool _wasFireHeld;

    private bool _isActive;

    // 未設定の Prefab を毎フレーム通知し続けないための記録。
    private bool _reportedMissingExplosionPrefab;
    private bool _reportedMissingLaserPrefab;
    private bool _reportedMissingChainLightningPrefab;
    private bool _reportedMissingMuzzlePrefab;
    private bool _reportedMissingHomingProjectilePrefab;
    private bool _reportedMissingHomingLaserPrefab;
    private bool _reportedMissingShotgunMuzzlePrefab;
    private bool _reportedMissingHitEffectPrefab;

    // Lightning 用の既定値。ShotSpec の調整値が 0（未設定）のときだけ使う。
    private const float DefaultChainRadius = 2f;
    private const float DefaultShockDuration = 3f;

    // 毎フレーム new しないよう使い回す。
    private readonly List<ShotSpec> _shots = new List<ShotSpec>();
    private RaycastHit[] _hitBuf = new RaycastHit[16];
    private Collider[] _overlapBuf = new Collider[32];
    private readonly List<ChainCandidate> _chainCandidates = new List<ChainCandidate>();

    // 貫通中に同じ相手へ二重にダメージを入れないための記録（#39 の剣と同じ考え方）。
    private readonly HashSet<IDamageable> _hitThisShot = new HashSet<IDamageable>();

    private GameObject _shotEffectObject;
    private ILaserShotEffect _shotEffect;
    private bool _shotEffectPlaying;
    private Vector3 _shotEffectOrigin;
    private Vector3 _shotEffectDirection;
    private Transform _shotEffectFirePoint;
    private Transform _shotEffectStopSource;
    private float _shotEffectLength;
    private float _shotEffectRange;
    private int _shotEffectPierceCount;

    private GameObject _chainLightningObject;
    private ChainLightningEffect _chainLightning;
    private readonly List<GunMuzzleEffect> _muzzleEffects = new List<GunMuzzleEffect>();
    private readonly HashSet<Transform> _flashedFirePoints = new HashSet<Transform>();
    private ShotgunMuzzleEffect _shotgunMuzzleEffect;

    private Collider[] _explosionOverlap = new Collider[16];
    private readonly HashSet<IDamageable> _explosionTargets = new HashSet<IDamageable>();

    private struct ExplosionTargetHit
    {
        public Vector3 Point;
        public Vector3 Normal;
        public float Distance;
    }

    private readonly Dictionary<IDamageable, ExplosionTargetHit> _explosionTargetHits =
        new Dictionary<IDamageable, ExplosionTargetHit>();

    // 通常レートでは全バーストを完走。極端な連射時は上限を超えず循環再利用する。
    private const int MaxExplosionEffects = 8;
    private readonly List<GunExplosionEffect> _explosionEffects = new List<GunExplosionEffect>();
    private int _nextExplosionEffect;

    // 拡散弾の同時命中や連射に足りる数。上限を超えたら古いものから使い回す。
    private const int MaxHitEffects = 16;

    // 敵の表面にめり込んで加算描画が隠れないよう、法線方向へ少し浮かせる。
    private const float HitEffectSurfaceOffset = 0.02f;
    private readonly List<EnemyHitEffect> _hitEffects = new List<EnemyHitEffect>();
    private int _nextHitEffect;

    private sealed class ActiveExplosiveProjectile
    {
        public GameObject Object;
        public ShotSpec Spec;
        public Vector3 Direction;
        public float Elapsed;
    }

    private readonly List<ActiveExplosiveProjectile> _explosiveProjectiles =
        new List<ActiveExplosiveProjectile>();

    private readonly Dictionary<GameObject, List<HomingProjectile>> _homingProjectilePools =
        new Dictionary<GameObject, List<HomingProjectile>>();
    private readonly List<HomingProjectile> _activeHomingProjectiles = new List<HomingProjectile>();
    private readonly HashSet<HomingProjectile> _allHomingProjectiles =
        new HashSet<HomingProjectile>();
    private bool _destroyingHomingProjectiles;

    // 飛行中のホーミング弾1発につき軌跡エフェクトを1つ割り当てる。
    // 10発/秒 × 飛行時間＋消える時間で足りる数。超えたら演出だけ省く。
    private const int MaxHomingLaserEffects = 32;
    private readonly List<HomingLaserEffect> _homingLaserEffects = new List<HomingLaserEffect>();
    private readonly Dictionary<HomingProjectile, HomingLaserEffect> _homingLaserByProjectile =
        new Dictionary<HomingProjectile, HomingLaserEffect>();

    private static readonly List<IWeaponModule> _noModules = new List<IWeaponModule>();
    private static readonly DistanceComparer _byDistance = new DistanceComparer();
    private static readonly ChainDistanceComparer _chainByDistance = new ChainDistanceComparer();

    /// <summary>装着モジュール。Host が無い Sandbox でも空リストで動く。</summary>
    private IReadOnlyList<IWeaponModule> Modules => _host != null ? _host.Modules : _noModules;

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        // 購読は「これから起きる変化」しか受け取れないので、今の状態をここで1回同期する。
        _isActive = GameManager.Instance == null || GameManager.Instance.Phase == GamePhase.InStage;
        _wasFireHeld = false;
        _nextFireTime = 0f;
        StopShotEffect();
        StopChainLightning();
        StopMuzzleEffect();

        //overheatRegistryに過熱率を適用
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        StopTriggerAnimation();
        StopShotEffect();
        StopChainLightning();
        StopMuzzleEffect();
        DestroyShotEffect();
        DestroyChainLightning();
        DestroyMuzzleEffect();
        DestroyExplosionEffects();
        DestroyHitEffects();
        ClearExplosiveProjectiles();
        DestroyHomingProjectiles();
        DestroyHomingLaserEffects();
    }

    private void OnDestroy()
    {
        ClearExplosiveProjectiles();
        DestroyHomingProjectiles();
        DestroyHomingLaserEffects();
        DestroyExplosionEffects();
        DestroyHitEffects();
        DestroyShotEffect();
        DestroyChainLightning();
        DestroyMuzzleEffect();
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        _isActive = next == GamePhase.InStage;
        if (!_isActive)
        {
            StopTriggerAnimation();
            StopShotEffect();
            StopChainLightning();
            StopMuzzleEffect();
            StopExplosionEffects();
            StopHitEffects();
            ClearExplosiveProjectiles();
            ClearHomingProjectiles();
            StopHomingLaserEffects();
        }
    }

    private void LateUpdate()
    {
        AdvanceTriggerAnimation(Time.deltaTime);
        FollowStoppingShotEffect();
    }

    /// <summary>
    /// 停止後の残光も銃口に追従させる。船が進んでもビームの根元だけ取り残されないようにする（#260）。
    /// 収束中以外は何もしない。
    /// </summary>
    private void FollowStoppingShotEffect()
    {
        if (_shotEffectObject == null || _shotEffect == null || _shotEffectStopSource == null)
            return;

        _shotEffect.FollowStopping(_shotEffectStopSource.position);
    }

    private void AdvanceTriggerAnimation(float deltaTime)
    {
        if (_triggerAnimationTime < 0f)
            return;

        _triggerAnimationTime += deltaTime;
        if (_triggerAnimationTime >= _triggerAnimationClip.length)
        {
            StopTriggerAnimation();
            return;
        }

        _triggerAnimationClip.SampleAnimation(_triggerAnimationRoot, _triggerAnimationTime);
    }

    private void StopTriggerAnimation()
    {
        if (_triggerAnimationTime < 0f)
            return;

        _triggerAnimationClip.SampleAnimation(_triggerAnimationRoot, 0f);
        _triggerAnimationTime = -1f;
    }

    private void Update()
    {
        UpdateExplosiveProjectiles();

        // ★Debug.DrawRay は Scene ビュー専用で、実機・Game ビューには何も出ない。
        //   実機で「撃てているのか」がまったく分からなかったので、LineRenderer で見せる。
        if (_muzzle == null)
        {
            StopShotEffect();
            return;
        }

        Debug.DrawRay(_muzzle.position, _muzzle.forward * _stats.Range, Color.red);
        DrawAimBeam();

        if (!_isActive)
        {
            StopShotEffect();
            ClearExplosiveProjectiles();
            return;
        }

        bool fireHeld = _input != null && _input.FireHeld;
        bool firePressed = _input != null && _input.FirePressed;
        bool wasOverHeat = _isOverHeat;

        UpdateOverHeat(fireHeld);

        // 過熱したフレームと、過熱から回復したフレームでは射撃しない。
        // 回復後は次のフレームから、保持中なら通常どおり再開する。
        if (wasOverHeat || _isOverHeat)
        {
            StopShotEffect();
            StopChainLightning();
            _nextFireTime = _isOverHeat ? Time.time + GetFireInterval() : Time.time;
        }
        else if (fireHeld || firePressed)
        {
            FireAtRate(firePressed || (fireHeld && !_wasFireHeld));
            RefreshShotEffect();
        }
        else
        {
            StopShotEffect();
            // Lightning は短命バーストなので、離した時は自然に消えるのを待つ（即時 Stop しない）。
        }

        _wasFireHeld = fireHeld;

        //ここで過熱率をUIからも読めるようにRegistryに登録
        GunOverheatRegistry.Register(_percentageOfOverHeat, _isOverHeat);
    }

    private void UpdateOverHeat(bool fireHeld)
    {
        // ボタンを離しても、次に撃てる時刻までは射撃中として加熱する。
        bool isFiring = fireHeld || Time.time < _nextFireTime;
        if (isFiring && !_isOverHeat)
        {
            _percentageOfOverHeat += Time.deltaTime / Mathf.Max(0.001f, _timeToOverHeat);
        }
        else
        {
            _percentageOfOverHeat -= Time.deltaTime / Mathf.Max(0.001f, _timeToRecoverOverHeat);
        }

        if (_percentageOfOverHeat < 0f)
        {
            _percentageOfOverHeat = 0f;
            _isOverHeat = false;
        }

        if (_percentageOfOverHeat > 1f)
        {
            _isOverHeat = true;
        }
    }

    private float GetFireInterval()
    {
        return 1f / Mathf.Max(0.01f, _stats.FireRate);
    }

    private void FireAtRate(bool resetSchedule)
    {
        if (resetSchedule)
        {
            _nextFireTime = Mathf.Max(_nextFireTime, Time.time);
        }

        // 次回時刻を「現在時刻 + 間隔」ではなく予定時刻から進める。
        // フレームが一度遅れても、長押し中のダメージTickの基準がずれない。
        while (Time.time >= _nextFireTime)
        {
            float interval = Fire();
            _nextFireTime += interval;
        }
    }

    /// <summary>
    /// 1回の発射。長押し中はShotSpecに応じた間隔でダメージTickを実行する。
    /// 撃つ弾の中身はモジュールが決め、ここは「集めて実行する」だけ。
    /// ★順番に意味がある：FireContext は readonly なので、作る前にダメージを確定させる。
    /// </summary>
    private float Fire()
    {
        float fireInterval = GetFireInterval();
        bool hasCustomReplacementInterval = false;

        // ① 常時補正を全モジュールに通して基礎ダメージを決める（HP低下時攻撃アップ等）
        float baseDamage = _stats.Damage;
        foreach (IWeaponModule m in Modules)
        {
            m.ModifyDamage(ref baseDamage);
        }

        // ② 確定したダメージで発射情報を作る
        var ctx = new FireContext(_muzzle.position, _muzzle.forward, baseDamage);

        // ③ 各モジュールが「撃つ弾」をリストに足す。誰も他人の弾を書き換えない
        _shots.Clear();
        foreach (IWeaponModule m in Modules)
        {
            m.OnFire(in ctx, _shots);
        }

        for (int i = 0; i < _shots.Count; i++)
        {
            ShotSpec shot = _shots[i];
            if (!shot.ApplyDamageModifiers)
            {
                continue;
            }

            foreach (IWeaponModule m in Modules)
            {
                m.ModifyDamage(ref shot.Damage);
            }
            _shots[i] = shot;
        }

        // ④ 基本射撃の代わりになる弾（ReplacesBasic）が1つも無ければ、基本射撃を足す（#49）
        bool hasPrimary = false;
        bool hasSpreadShot = false;
        bool usesLaser = false;
        foreach (ShotSpec s in _shots)
        {
            hasSpreadShot |= s.Kind == ShotKind.Spread;
            usesLaser |= s.UsesLaserEffect;
            if (s.ReplacesBasic)
            {
                hasPrimary = true;
                if (s.FireInterval > 0f)
                {
                    fireInterval = hasCustomReplacementInterval
                        ? Mathf.Min(fireInterval, s.FireInterval)
                        : s.FireInterval;
                    hasCustomReplacementInterval = true;
                }
            }
        }

        int basicIndex = -1;
        if (!hasPrimary)
        {
            basicIndex = _shots.Count;
            _shots.Add(ShotSpec.Basic(in ctx));
        }

        if (_triggerAnimationClip != null && _triggerAnimationRoot != null)
        {
            _triggerAnimationTime = 0f;
            _triggerAnimationClip.SampleAnimation(_triggerAnimationRoot, 0f);
        }
        StopMuzzleEffect();
        _flashedFirePoints.Clear();
        int muzzleIndex = 0;

        // 発砲音。ショットガン装着時は基本の発砲音と置き換える（#88）。
        // ★レーザーは撃っている間ずっと鳴るループ音があるので重ねない
        //   （レーザーは短い間隔で Tick するので、ここで鳴らすと連打音になる）。
        if (!usesLaser)
        {
            SeId fireSe = hasSpreadShot ? SeId.ShotgunFire : SeId.GunFire;
            GameManager.Instance?.RequestSe(fireSe, _muzzle.position);
        }

        // ⑤ Kind に応じて実際に撃つ
        for (int i = 0; i < _shots.Count; i++)
        {
            ShotSpec s = _shots[i];

            // ★発砲の光は主の弾（基本射撃か、それを置き換える弾）にだけ出す。
            //   追加系（爆発・伝播雷撃・ホーミング）はモジュール部品の先から撃つので、ここで光らせると
            //   銃口と部品の先で上下に2つ光って見える。追加系は弾そのもの（弾体・雷・光線）が見えるので光は要らない。
            bool isPrimary = s.ReplacesBasic || i == basicIndex;
            if (isPrimary && _flashedFirePoints.Add(s.FirePoint != null ? s.FirePoint : _muzzle))
                PlayMuzzleEffect(in s, ref muzzleIndex);
            Execute(in s);
        }

        return fireInterval;
    }

    /// <summary>撃ち方ごとの実行。分岐が増えるのは「新しい撃ち方」を足すときだけ（モジュール追加では増えない）。</summary>
    private void Execute(in ShotSpec s)
    {
        switch (s.Kind)
        {
            case ShotKind.Hitscan:
                ExecuteHitscan(in s);
                break;

            case ShotKind.Spread:
                ExecuteSpread(in s);
                break;

            case ShotKind.Piercing:
                ExecutePiercing(in s);
                break;

            case ShotKind.Lightning:
                ExecuteLightning(in s);
                break;

            case ShotKind.Explosive:
                ExecuteExplosive(in s);
                break;

            case ShotKind.Homing:
                ExecuteHoming(in s);
                break;

            default:
                Debug.LogWarning($"[GunWeapon] ShotKind.{s.Kind} は未実装です。");
                break;
        }
    }

    /// <summary>基本射撃。最初に当たった1体だけにダメージ。</summary>
    private void ExecuteHitscan(in ShotSpec s)
    {
        if (
            !Physics.Raycast(
                s.Origin,
                s.Direction,
                out RaycastHit hit,
                GetShotRange(in s),
                _damageableMask
            )
        )
        {
            return;
        }

        ApplyHit(in hit, s.Damage, s.Kind);
    }

    private void ExecuteSpread(in ShotSpec s)
    {
        Vector3 forward =
            s.Direction.sqrMagnitude > 0.000001f ? s.Direction.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 0.000001f)
        {
            right = Vector3.Cross(Vector3.forward, forward);
        }
        right.Normalize();
        Vector3 up = Vector3.Cross(forward, right).normalized;

        float halfAngle = Mathf.Clamp(s.SpreadAngle * 0.5f, 0f, 180f) * Mathf.Deg2Rad;
        float minimumCosine = Mathf.Cos(halfAngle);
        float range = GetShotRange(in s);
        int pelletCount = Mathf.Max(0, s.PelletCount);

        for (int i = 0; i < pelletCount; i++)
        {
            float cosine = Random.Range(minimumCosine, 1f);
            float sine = Mathf.Sqrt(1f - cosine * cosine);
            float azimuth = Random.Range(0f, Mathf.PI * 2f);
            Vector3 radial = right * Mathf.Cos(azimuth) + up * Mathf.Sin(azimuth);
            Vector3 direction = (forward * cosine + radial * sine).normalized;

            if (Physics.Raycast(s.Origin, direction, out RaycastHit hit, range, _damageableMask))
            {
                ApplyHit(in hit, s.Damage, s.Kind);
            }
        }
    }

    /// <summary>貫通弾。1回の射撃またはダメージTickで、手前から最大PierceCount体にダメージを与える。</summary>
    private void ExecutePiercing(in ShotSpec s)
    {
        Vector3 direction =
            s.Direction.sqrMagnitude > 0.000001f ? s.Direction.normalized : transform.forward;
        float range = GetShotRange(in s);
        // 命中時は最後に貫通した対象の当たり点、対象なしなら射程端を表示終端にする。
        Vector3 endpoint = s.Origin + direction * range;

        // ★Raycast は最初の1体しか返さないので、当たった全部を取ってから手前順に並べ替える。
        int count = CollectPiercingHits(s.Origin, direction, range);

        if (count > 0)
        {
            System.Array.Sort(_hitBuf, 0, count, _byDistance);

            _hitThisShot.Clear();
            int pierced = 0;
            for (int i = 0; i < count && pierced < s.PierceCount; i++)
            {
                // 相手が複数 Collider を持つと同じ敵に何度も入るので、1体1回に潰す。
                IDamageable target = _hitBuf[i].collider.GetComponentInParent<IDamageable>();
                if (target == null || !_hitThisShot.Add(target))
                {
                    continue;
                }

                ApplyHit(in _hitBuf[i], s.Damage, s.Kind);
                endpoint = _hitBuf[i].point;
                pierced++;
            }
        }

        PlayShotEffect(in s, endpoint);
    }

    /// <summary>
    /// 伝播雷撃。初撃を Raycast で当て、そこから直前の着弾点を中心に
    /// 最大 ChainCount 体（初撃を含まない）へ近い順に伝播する。
    /// </summary>
    private void ExecuteLightning(in ShotSpec s)
    {
        Vector3 direction =
            s.Direction.sqrMagnitude > 0.000001f ? s.Direction.normalized : transform.forward;

        if (
            !Physics.Raycast(
                s.Origin,
                direction,
                out RaycastHit firstHit,
                GetShotRange(in s),
                _damageableMask
            )
        )
        {
            return;
        }

        IDamageable firstTarget = firstHit.collider.GetComponentInParent<IDamageable>();
        if (firstTarget == null)
        {
            return;
        }

        // 初撃。Shocked は伝播先だけに付けるので、ここでは付けない。
        ApplyHit(in firstHit, s.Damage, s.Kind);

        // 見た目は着弾した弾だけに流す。ミスや実体なし（IDamageable が無い）では何も再生しない。
        PlayChainSegment(s.Origin, firstHit.point);
        GameManager.Instance?.RequestSe(SeId.Lightning, firstHit.point);

        int chainCount = Mathf.Max(0, s.ChainCount);
        if (chainCount == 0)
        {
            return;
        }

        float radius = s.ChainRadius > 0f ? s.ChainRadius : DefaultChainRadius;
        float shockDuration = s.ShockDuration > 0f ? s.ShockDuration : DefaultShockDuration;

        // 初撃を「伝播済み」に入れて、同じ相手へ二重に伝播しないようにする。
        _hitThisShot.Clear();
        _hitThisShot.Add(firstTarget);

        Vector3 lastPoint = firstHit.point;
        // エフェクトは最大7セグメント。ダメージ伝播はそのまま、見た目だけ上限で止める。
        int playedSegments = 1;
        for (int i = 0; i < chainCount; i++)
        {
            if (!TryFindNextChainTarget(lastPoint, radius, out ChainCandidate next))
            {
                break;
            }

            Vector3 normal = (lastPoint - next.Point).normalized;
            ApplyDamageTo(next.Target, next.Point, normal, s.Damage, s.Kind);

            // 伝播先だけに Shocked。受け手が未対応（障害物等）なら何もしない。
            if (next.Target is IStatusReceiver receiver)
            {
                receiver.ApplyStatus(new StatusInfo(StatusKind.Shocked, 0f, shockDuration));
            }

            if (playedSegments < ChainLightningEffect.MaximumSegments)
            {
                PlayChainSegment(lastPoint, next.Point);
                playedSegments++;
            }

            lastPoint = next.Point;
        }

        _hitThisShot.Clear();
    }

    /// <summary>
    /// 直前の着弾点を中心に、まだ伝播していない最寄りの対象を1体探す。
    /// 複数 Collider を持つ同じ対象は1体に潰し、IDamageable が無い物と
    /// 障害物（BuildsCombo=false）は候補にしない。
    /// </summary>
    private bool TryFindNextChainTarget(Vector3 center, float radius, out ChainCandidate result)
    {
        int count;
        while (true)
        {
            count = Physics.OverlapSphereNonAlloc(center, radius, _overlapBuf, _damageableMask);
            if (count < _overlapBuf.Length)
            {
                break;
            }

            System.Array.Resize(ref _overlapBuf, _overlapBuf.Length * 2);
        }

        _chainCandidates.Clear();
        for (int i = 0; i < count; i++)
        {
            Collider col = _overlapBuf[i];
            IDamageable target = col.GetComponentInParent<IDamageable>();
            if (target == null || !target.BuildsCombo || _hitThisShot.Contains(target))
            {
                continue;
            }

            Vector3 point = col.ClosestPoint(center);
            _chainCandidates.Add(new ChainCandidate(target, point, (point - center).sqrMagnitude));
        }

        if (_chainCandidates.Count == 0)
        {
            result = default;
            return false;
        }

        // OverlapSphere は順序未保証なので、最寄り優先で決定的に扱う。
        _chainCandidates.Sort(_chainByDistance);

        // 同じ対象の複数 Collider は、最寄りの1体だけを採用する。
        for (int i = 0; i < _chainCandidates.Count; i++)
        {
            ChainCandidate candidate = _chainCandidates[i];
            if (_hitThisShot.Add(candidate.Target))
            {
                result = candidate;
                return true;
            }
        }

        result = default;
        return false;
    }

    /// <summary>爆発弾Prefabを銃口から射出する。衝突と爆発はGunWeaponが管理する。</summary>
    private void ExecuteExplosive(in ShotSpec s)
    {
        if (s.ProjectilePrefab == null)
        {
            Debug.LogWarning("[GunWeapon] Explosive shot has no projectile prefab.", this);
            return;
        }

        Vector3 direction =
            s.Direction.sqrMagnitude > 0.000001f ? s.Direction.normalized : transform.forward;
        GameObject projectile = Instantiate(
            s.ProjectilePrefab,
            s.Origin,
            Quaternion.LookRotation(direction)
        );
        if (projectile == null)
            return;

        projectile.SetActive(true);
        _explosiveProjectiles.Add(
            new ActiveExplosiveProjectile
            {
                Object = projectile,
                Spec = s,
                Direction = direction,
                Elapsed = 0f,
            }
        );
    }

    /// <summary>Homing Projectile Prefab を武器所有プールから射出する。</summary>
    private void ExecuteHoming(in ShotSpec s)
    {
        HomingProjectile prefabProjectile =
            s.ProjectilePrefab != null ? s.ProjectilePrefab.GetComponent<HomingProjectile>() : null;
        if (prefabProjectile == null)
        {
            if (!_reportedMissingHomingProjectilePrefab)
            {
                _reportedMissingHomingProjectilePrefab = true;
                Debug.LogWarning(
                    "[GunWeapon] Homing shot requires a ProjectilePrefab with HomingProjectile; shot skipped.",
                    this
                );
            }
            return;
        }

        HomingProjectile projectile = RentHomingProjectile(s.ProjectilePrefab);
        if (projectile == null)
            return;

        projectile.transform.SetParent(null, true);
        if (
            !projectile.Launch(
                in s,
                this,
                _damageableMask,
                s.ProjectilePrefab,
                ReturnHomingProjectile
            )
        )
        {
            ReturnHomingProjectile(projectile);
            return;
        }

        _activeHomingProjectiles.Add(projectile);
        projectile.gameObject.SetActive(true);
        PlayHomingLaserEffect(projectile);
        GameManager.Instance?.RequestSe(SeId.HomingLaunch, s.Origin);
    }

    /// <summary>ホーミング弾に軌跡エフェクトを付けて再生する。先端は弾の位置に追従する。</summary>
    private void PlayHomingLaserEffect(HomingProjectile projectile)
    {
        if (_homingLaserEffectPrefab == null)
        {
            if (!_reportedMissingHomingLaserPrefab)
            {
                _reportedMissingHomingLaserPrefab = true;
                Debug.LogError(
                    "[GunWeapon] _homingLaserEffectPrefab が未設定です。ホーミング軌跡演出を再生しません。",
                    this
                );
            }
            return;
        }

        HomingLaserEffect effect = null;
        foreach (HomingLaserEffect candidate in _homingLaserEffects)
        {
            if (candidate != null && !candidate.IsPlaying)
            {
                effect = candidate;
                break;
            }
        }

        if (effect == null)
        {
            if (_homingLaserEffects.Count >= MaxHomingLaserEffects)
                return;

            effect = Instantiate(_homingLaserEffectPrefab);
            if (effect == null)
                return;

            effect.gameObject.name = $"Homing Laser Effect ({_homingLaserEffects.Count})";
            effect.gameObject.hideFlags = HideFlags.HideAndDontSave;
            _homingLaserEffects.Add(effect);
        }

        effect.transform.position = projectile.transform.position;
        effect.Play(projectile.transform);
        _homingLaserByProjectile[projectile] = effect;
    }

    /// <summary>弾が消えるときに軌跡の追従を切り、尾を自然に消させる。</summary>
    private void ReleaseHomingLaserEffect(HomingProjectile projectile)
    {
        if (
            projectile == null
            || !_homingLaserByProjectile.TryGetValue(projectile, out HomingLaserEffect effect)
        )
            return;

        _homingLaserByProjectile.Remove(projectile);
        if (effect != null)
            effect.Release();
    }

    private void StopHomingLaserEffects()
    {
        _homingLaserByProjectile.Clear();
        foreach (HomingLaserEffect effect in _homingLaserEffects)
            if (effect != null)
                effect.Stop();
    }

    private void DestroyHomingLaserEffects()
    {
        _homingLaserByProjectile.Clear();
        foreach (HomingLaserEffect effect in _homingLaserEffects)
            if (effect != null)
                Destroy(effect.gameObject);
        _homingLaserEffects.Clear();
    }

    private HomingProjectile RentHomingProjectile(GameObject prefab)
    {
        if (!_homingProjectilePools.TryGetValue(prefab, out List<HomingProjectile> pool))
        {
            pool = new List<HomingProjectile>();
            _homingProjectilePools.Add(prefab, pool);
        }

        while (pool.Count > 0)
        {
            int lastIndex = pool.Count - 1;
            HomingProjectile projectile = pool[lastIndex];
            pool.RemoveAt(lastIndex);
            if (projectile == null)
                continue;

            projectile.gameObject.SetActive(false);
            return projectile;
        }

        GameObject instance = Instantiate(prefab);
        HomingProjectile created =
            instance != null ? instance.GetComponent<HomingProjectile>() : null;
        if (created == null)
        {
            if (instance != null)
                Destroy(instance);
            return null;
        }

        instance.SetActive(false);
        _allHomingProjectiles.Add(created);
        return created;
    }

    private void ReturnHomingProjectile(HomingProjectile projectile)
    {
        _activeHomingProjectiles.Remove(projectile);
        if (projectile == null)
            return;

        // 弾を非表示にする前に、最後の位置を軌跡の先端として確定させる。
        ReleaseHomingLaserEffect(projectile);

        if (_destroyingHomingProjectiles)
        {
            Destroy(projectile.gameObject);
            return;
        }

        if (projectile.PoolPrefab == null)
        {
            _allHomingProjectiles.Remove(projectile);
            Destroy(projectile.gameObject);
            return;
        }

        projectile.gameObject.SetActive(false);
        if (
            !_homingProjectilePools.TryGetValue(
                projectile.PoolPrefab,
                out List<HomingProjectile> pool
            )
        )
        {
            pool = new List<HomingProjectile>();
            _homingProjectilePools.Add(projectile.PoolPrefab, pool);
        }
        pool.Add(projectile);
    }

    private void ClearHomingProjectiles()
    {
        var snapshot = new List<HomingProjectile>(_activeHomingProjectiles);
        foreach (HomingProjectile projectile in snapshot)
        {
            if (projectile == null)
                continue;

            projectile.Cancel();
            if (_activeHomingProjectiles.Contains(projectile))
                ReturnHomingProjectile(projectile);
        }
        _activeHomingProjectiles.Clear();
    }

    private void DestroyHomingProjectiles()
    {
        _destroyingHomingProjectiles = true;
        ClearHomingProjectiles();

        foreach (HomingProjectile projectile in _allHomingProjectiles)
        {
            if (projectile != null)
                Destroy(projectile.gameObject);
        }
        _allHomingProjectiles.Clear();
        _homingProjectilePools.Clear();
        _activeHomingProjectiles.Clear();
        _destroyingHomingProjectiles = false;
    }

    private void UpdateExplosiveProjectiles()
    {
        for (int i = _explosiveProjectiles.Count - 1; i >= 0; i--)
        {
            ActiveExplosiveProjectile projectile = _explosiveProjectiles[i];
            if (projectile.Object == null)
            {
                _explosiveProjectiles.RemoveAt(i);
                continue;
            }

            float fuseSeconds = Mathf.Max(0.01f, projectile.Spec.ProjectileFuseSeconds);
            float remaining = Mathf.Max(0f, fuseSeconds - projectile.Elapsed);
            float stepTime = Mathf.Min(Mathf.Max(0f, Time.deltaTime), remaining);
            float travelDistance = Mathf.Max(0f, projectile.Spec.ProjectileSpeed) * stepTime;
            Vector3 position = projectile.Object.transform.position;

            if (
                travelDistance > 0f
                && Physics.Raycast(
                    position,
                    projectile.Direction,
                    out RaycastHit hit,
                    travelDistance,
                    _damageableMask
                )
            )
            {
                IDamageable directTarget = hit.collider.GetComponentInParent<IDamageable>();
                if (directTarget != null)
                {
                    projectile.Object.transform.position = hit.point;
                    Explode(in projectile.Spec, hit.point, hit.normal, directTarget);
                    Destroy(projectile.Object);
                    _explosiveProjectiles.RemoveAt(i);
                    continue;
                }
            }

            projectile.Object.transform.position = position + projectile.Direction * travelDistance;
            projectile.Elapsed += stepTime;
            if (projectile.Elapsed + 0.0001f < fuseSeconds)
                continue;

            Explode(
                in projectile.Spec,
                projectile.Object.transform.position,
                -projectile.Direction,
                null
            );
            Destroy(projectile.Object);
            _explosiveProjectiles.RemoveAt(i);
        }
    }

    private void Explode(in ShotSpec spec, Vector3 point, Vector3 normal, IDamageable directTarget)
    {
        Vector3 impactNormal = normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;

        PlayExplosionEffect(point, spec.ExplosionRadius);
        GameManager.Instance?.RequestSe(SeId.Explosion, point);
        _explosionTargets.Clear();
        _explosionTargetHits.Clear();
        if (directTarget != null)
        {
            _explosionTargets.Add(directTarget);
            ApplyDamageTo(directTarget, point, impactNormal, spec.DirectDamage, spec.Kind);
        }

        int count;
        while (true)
        {
            count = Physics.OverlapSphereNonAlloc(
                point,
                Mathf.Max(0.01f, spec.ExplosionRadius),
                _explosionOverlap,
                _damageableMask
            );
            if (count < _explosionOverlap.Length)
                break;
            System.Array.Resize(ref _explosionOverlap, _explosionOverlap.Length * 2);
        }

        for (int i = 0; i < count; i++)
        {
            Collider collider = _explosionOverlap[i];
            if (collider == null)
                continue;
            IDamageable target = collider.GetComponentInParent<IDamageable>();
            if (target == null || _explosionTargets.Contains(target))
                continue;

            Vector3 hitPoint = collider.ClosestPoint(point);
            Vector3 hitNormal = hitPoint - point;
            float distance = hitNormal.magnitude;
            hitNormal = distance > 0.000001f ? hitNormal / distance : impactNormal;
            if (
                _explosionTargetHits.TryGetValue(target, out ExplosionTargetHit existing)
                && existing.Distance <= distance
            )
                continue;

            _explosionTargetHits[target] = new ExplosionTargetHit
            {
                Point = hitPoint,
                Normal = hitNormal,
                Distance = distance,
            };
        }

        foreach (KeyValuePair<IDamageable, ExplosionTargetHit> entry in _explosionTargetHits)
        {
            ExplosionTargetHit hit = entry.Value;
            float damage =
                hit.Distance <= Mathf.Max(0f, spec.ExplosionFalloffThreshold)
                    ? spec.Damage
                    : spec.Damage * 0.5f;
            ApplyDamageTo(entry.Key, hit.Point, hit.Normal, damage, spec.Kind);
        }
        System.Array.Clear(_explosionOverlap, 0, count);
        _explosionTargets.Clear();
        _explosionTargetHits.Clear();
    }

    private void ClearExplosiveProjectiles()
    {
        foreach (ActiveExplosiveProjectile projectile in _explosiveProjectiles)
        {
            if (projectile.Object != null)
                Destroy(projectile.Object);
        }
        _explosiveProjectiles.Clear();
    }

    private void PlayExplosionEffect(Vector3 point, float explosionRadius)
    {
        if (_explosionEffectPrefab == null)
        {
            if (!_reportedMissingExplosionPrefab)
            {
                _reportedMissingExplosionPrefab = true;
                Debug.LogError(
                    "[GunWeapon] _explosionEffectPrefab が未設定です。爆発演出を再生しません。",
                    this
                );
            }
            return;
        }

        GunExplosionEffect effect = null;
        foreach (GunExplosionEffect candidate in _explosionEffects)
        {
            if (candidate != null && !candidate.IsPlaying)
            {
                effect = candidate;
                break;
            }
        }
        if (effect == null && _explosionEffects.Count < MaxExplosionEffects)
        {
            GameObject go = Instantiate(_explosionEffectPrefab).gameObject;
            go.name = $"E5 Explosion Effect ({_explosionEffects.Count})";
            go.hideFlags = HideFlags.HideAndDontSave;
            effect = go.GetComponent<GunExplosionEffect>();
            if (effect == null)
            {
                Destroy(go);
                return;
            }
            _explosionEffects.Add(effect);
        }
        else if (effect == null)
        {
            effect = _explosionEffects[_nextExplosionEffect];
            _nextExplosionEffect = (_nextExplosionEffect + 1) % MaxExplosionEffects;
        }
        if (effect == null)
            return;

        effect.transform.SetPositionAndRotation(point, Quaternion.identity);
        effect.Play(explosionRadius);
    }

    private void StopExplosionEffects()
    {
        foreach (GunExplosionEffect effect in _explosionEffects)
            if (effect != null)
                effect.Stop();
    }

    private void DestroyExplosionEffects()
    {
        foreach (GunExplosionEffect effect in _explosionEffects)
        {
            if (effect == null)
                continue;
            effect.ClearGeneratedLayers();
            Destroy(effect.gameObject);
        }
        _explosionEffects.Clear();
        _nextExplosionEffect = 0;
    }

    private void PlayShotEffect(in ShotSpec s, Vector3 endpoint)
    {
        if (!s.UsesLaserEffect)
        {
            StopShotEffect();
            return;
        }

        if (!EnsureShotEffect())
        {
            StopShotEffect();
            return;
        }

        _shotEffectOrigin = s.Origin;
        _shotEffectDirection = s.Direction;
        _shotEffectFirePoint = s.FirePoint != null ? s.FirePoint : _muzzle;
        _shotEffectStopSource = null;
        _shotEffectLength = Vector3.Distance(s.Origin, endpoint);
        _shotEffectRange = GetShotRange(in s);
        _shotEffectPierceCount = Mathf.Max(1, s.PierceCount);

        if (!_shotEffectPlaying)
        {
            _shotEffect.Play(_shotEffectOrigin, _shotEffectDirection, _shotEffectLength);
            _shotEffectPlaying = true;

            // レーザーは撃っている間ずっと鳴らす。止めるのは StopShotEffect。
            GameManager.Instance?.RequestSeLoop(SeId.Laser, this, _muzzle);
        }
        else
        {
            _shotEffect.Refresh(_shotEffectOrigin, _shotEffectDirection, _shotEffectLength);
        }
    }

    private bool EnsureShotEffect()
    {
        if (_shotEffectObject != null && _shotEffect != null)
            return true;

        DestroyShotEffect();

        if (_laserEffectPrefab == null)
        {
            if (!_reportedMissingLaserPrefab)
            {
                _reportedMissingLaserPrefab = true;
                Debug.LogError(
                    "[GunWeapon] _laserEffectPrefab が未設定です。レーザー演出を再生しません。",
                    this
                );
            }
            return false;
        }

        _shotEffectObject = Instantiate(_laserEffectPrefab, transform, false).gameObject;
        _shotEffectObject.name = "E7 Laser Effect (Runtime)";
        _shotEffectObject.hideFlags = HideFlags.HideAndDontSave;
        _shotEffect = _shotEffectObject.GetComponent<GunLaserEffect>();
        if (_shotEffect == null)
        {
            DestroyShotEffect();
            return false;
        }

        return _shotEffect != null;
    }

    private void RefreshShotEffect()
    {
        if (!_shotEffectPlaying || _shotEffectObject == null || _shotEffect == null)
        {
            return;
        }

        if (_shotEffectFirePoint != null)
        {
            _shotEffectOrigin = _shotEffectFirePoint.position;
            _shotEffectDirection =
                _shotEffectFirePoint.forward.sqrMagnitude > 0.000001f
                    ? _shotEffectFirePoint.forward.normalized
                    : transform.forward;
            Vector3 endpoint = FindPiercingEndpoint(
                _shotEffectOrigin,
                _shotEffectDirection,
                _shotEffectRange,
                _shotEffectPierceCount
            );
            _shotEffectLength = Vector3.Distance(_shotEffectOrigin, endpoint);
        }

        _shotEffect.Refresh(_shotEffectOrigin, _shotEffectDirection, _shotEffectLength);
    }

    private int CollectPiercingHits(Vector3 origin, Vector3 direction, float range)
    {
        int count;
        while (true)
        {
            count = Physics.RaycastNonAlloc(origin, direction, _hitBuf, range, _damageableMask);

            if (count < _hitBuf.Length)
                break;

            System.Array.Resize(ref _hitBuf, _hitBuf.Length * 2);
        }

        if (count > 0)
            System.Array.Sort(_hitBuf, 0, count, _byDistance);

        return count;
    }

    private Vector3 FindPiercingEndpoint(
        Vector3 origin,
        Vector3 direction,
        float range,
        int pierceCount
    )
    {
        Vector3 endpoint = origin + direction * range;
        int count = CollectPiercingHits(origin, direction, range);
        _hitThisShot.Clear();
        int pierced = 0;
        for (int i = 0; i < count && pierced < pierceCount; i++)
        {
            IDamageable target = _hitBuf[i].collider.GetComponentInParent<IDamageable>();
            if (target == null || !_hitThisShot.Add(target))
                continue;

            endpoint = _hitBuf[i].point;
            pierced++;
        }

        _hitThisShot.Clear();
        return endpoint;
    }

    private float GetShotRange(in ShotSpec s) => s.Range > 0f ? s.Range : _stats.Range;

    private void StopShotEffect()
    {
        // 収束に入る瞬間の銃口を覚えておき、残光が消えるまで LateUpdate で追従させる（#260）。
        // ★毎フレーム呼ばれるので、鳴らしていたときだけ止める依頼を出す。
        if (_shotEffectPlaying)
        {
            _shotEffectStopSource = _shotEffectFirePoint != null ? _shotEffectFirePoint : _muzzle;
            GameManager.Instance?.StopSeLoop(SeId.Laser, this);
        }

        _shotEffect?.Stop();
        _shotEffectPlaying = false;
        _shotEffectFirePoint = null;
    }

    private void DestroyShotEffect()
    {
        if (_shotEffectObject != null)
        {
            // HideAndDontSave の生成物は、親の破棄だけに任せず明示的に解放する。
            _shotEffectObject.SetActive(false);
            if (_shotEffect is GunLaserEffect effect)
                effect.ClearGeneratedLayers();
            Destroy(_shotEffectObject);
        }
        _shotEffect = null;
        _shotEffectObject = null;
        _shotEffectFirePoint = null;
        _shotEffectStopSource = null;
        _shotEffectPlaying = false;
    }

    /// <summary>
    /// Lightning 用エフェクトの1セグメントを即時再生する。Prefab は1回だけ生成して使い回す。
    /// </summary>
    private void PlayChainSegment(Vector3 from, Vector3 to)
    {
        if (!EnsureChainLightning())
        {
            return;
        }

        _chainLightning.Play(from, to);
    }

    /// <summary>
    /// Lightning 用エフェクトを初回だけ生成して使い回す。Prefab 未設定なら生成しないので、
    /// 演出なしでもゲームプレイはそのまま動く。
    /// </summary>
    private bool EnsureChainLightning()
    {
        if (_chainLightningObject != null && _chainLightning != null)
        {
            return true;
        }

        if (_chainLightningObject != null)
        {
            Destroy(_chainLightningObject);
            _chainLightningObject = null;
            _chainLightning = null;
        }

        if (_chainLightningEffectPrefab == null)
        {
            if (!_reportedMissingChainLightningPrefab)
            {
                _reportedMissingChainLightningPrefab = true;
                Debug.LogError(
                    "[GunWeapon] _chainLightningEffectPrefab が未設定です。伝播雷撃演出を再生しません。",
                    this
                );
            }
            return false;
        }

        _chainLightningObject = Instantiate(
            _chainLightningEffectPrefab,
            transform,
            false
        ).gameObject;
        _chainLightningObject.name = "Chain Lightning Effect (Runtime)";
        _chainLightningObject.hideFlags = HideFlags.HideAndDontSave;
        _chainLightning = _chainLightningObject.GetComponent<ChainLightningEffect>();
        if (_chainLightning == null)
        {
            Destroy(_chainLightningObject);
            _chainLightningObject = null;
            return false;
        }

        return true;
    }

    /// <summary>Lightning 用エフェクトをただちに隠す。未生成なら何もしない。</summary>
    private void StopChainLightning()
    {
        _chainLightning?.Stop();
    }

    /// <summary>
    /// 弾と同じ位置・向きで発光する。同時に発射する銃口の数だけ生成して再利用する。
    /// エフェクトは銃の子にして、プレイヤーが動いても火花が置き去りにならないようにする（#260）。
    /// </summary>
    private void PlayMuzzleEffect(in ShotSpec shot, ref int muzzleIndex)
    {
        Transform source = shot.FirePoint != null ? shot.FirePoint : _muzzle;
        if (source == null)
            return;

        Quaternion rotation = Quaternion.LookRotation(shot.Direction, source.up);

        if (shot.Kind == ShotKind.Spread)
        {
            if (_shotgunMuzzleEffectPrefab == null)
            {
                if (!_reportedMissingShotgunMuzzlePrefab)
                {
                    _reportedMissingShotgunMuzzlePrefab = true;
                    Debug.LogError(
                        "[GunWeapon] _shotgunMuzzleEffectPrefab が未設定です。発射演出を再生しません。",
                        this
                    );
                }
                return;
            }

            if (_shotgunMuzzleEffect == null)
            {
                _shotgunMuzzleEffect = Instantiate(_shotgunMuzzleEffectPrefab, transform, false);
                if (_shotgunMuzzleEffect == null)
                    return;

                _shotgunMuzzleEffect.gameObject.name = "Shotgun Muzzle Effect (Runtime)";
                _shotgunMuzzleEffect.gameObject.hideFlags = HideFlags.HideAndDontSave;
            }

            PlaceMuzzleEffect(_shotgunMuzzleEffect.transform, in shot, rotation);
            _shotgunMuzzleEffect.Play();
            return;
        }

        if (_muzzleEffectPrefab == null)
        {
            if (!_reportedMissingMuzzlePrefab)
            {
                _reportedMissingMuzzlePrefab = true;
                Debug.LogError(
                    "[GunWeapon] _muzzleEffectPrefab が未設定です。発射演出を再生しません。",
                    this
                );
            }
            return;
        }

        if (muzzleIndex == _muzzleEffects.Count)
        {
            var created = Instantiate(_muzzleEffectPrefab, transform, false);
            if (created == null)
            {
                return;
            }

            created.gameObject.name = "Gun Muzzle Effect (Runtime)";
            created.gameObject.hideFlags = HideFlags.HideAndDontSave;
            _muzzleEffects.Add(created);
        }

        GunMuzzleEffect effect = _muzzleEffects[muzzleIndex++];
        PlaceMuzzleEffect(effect.transform, in shot, rotation);
        effect.Play();
    }

    /// <summary>
    /// 発砲エフェクトを銃の子に置き、発射位置・向きに合わせる。
    /// 銃は一様に拡大されているため、親の拡大率を打ち消してワールド空間での大きさを保つ。
    /// </summary>
    private void PlaceMuzzleEffect(Transform effect, in ShotSpec shot, Quaternion rotation)
    {
        effect.SetParent(transform, false);
        effect.localPosition = transform.InverseTransformPoint(shot.Origin);
        effect.localRotation = Quaternion.Inverse(transform.rotation) * rotation;

        Vector3 scale = transform.lossyScale;
        effect.localScale = new Vector3(
            InverseScale(scale.x),
            InverseScale(scale.y),
            InverseScale(scale.z)
        );
    }

    private static float InverseScale(float value)
    {
        return Mathf.Abs(value) > 0.000001f ? 1f / value : 1f;
    }

    private void StopMuzzleEffect()
    {
        foreach (GunMuzzleEffect effect in _muzzleEffects)
            effect.Stop();
        _shotgunMuzzleEffect?.Stop();
    }

    private void DestroyMuzzleEffect()
    {
        foreach (GunMuzzleEffect effect in _muzzleEffects)
        {
            Destroy(effect.gameObject);
        }

        _muzzleEffects.Clear();

        if (_shotgunMuzzleEffect != null)
        {
            Destroy(_shotgunMuzzleEffect.gameObject);
        }

        _shotgunMuzzleEffect = null;
    }

    private void DestroyChainLightning()
    {
        if (_chainLightningObject != null)
            Destroy(_chainLightningObject);
        _chainLightning = null;
        _chainLightningObject = null;
    }

    /// <summary>1件の命中を処理する。ダメージ・コンボ報告・モジュールへの通知・演出をまとめる。</summary>
    private void ApplyHit(in RaycastHit hit, float damage, ShotKind shotKind)
    {
        IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
        if (target == null)
        {
            return;
        }

        ApplyDamageTo(target, hit.point, hit.normal, damage, shotKind);
    }

    /// <summary>1体への命中を処理する。Raycast と OverlapSphere（伝播雷撃）が共通で使う。</summary>
    private void ApplyDamageTo(
        IDamageable target,
        Vector3 point,
        Vector3 normal,
        float damage,
        ShotKind shotKind
    )
    {
        if (target == null || (target is Object unityTarget && unityTarget == null))
            return;

        target.TakeDamage(
            new DamageInfo(damage, point, normal, DamageType.Gun, SourceOf(shotKind))
        );

        // 障害物は数えない（#59）。GameManager が無い Sandbox でも落ちない書き方。
        if (target.BuildsCombo)
        {
            GameManager.Instance?.ReportHitLanded(DamageType.Gun);
        }

        // 命中時の追加効果（ドレイン等）。弾の種類に関係なく全モジュールへ配る。
        var hitCtx = new HitContext(point, normal, target, damage, WeaponKind.Gun, shotKind);
        foreach (IWeaponModule m in Modules)
        {
            m.OnHit(in hitCtx);
        }

        // 敵だけに出す（BuildsCombo: 敵=true / 障害物・プレイヤー=false）。
        // 爆発・雷撃は専用のエフェクトがあるので、直撃・範囲・伝播とも出さない。
        if (target.BuildsCombo && UsesHitEffect(shotKind))
        {
            SpawnHitEffect((target as Component)?.transform, point, normal);
            GameManager.Instance?.RequestSe(SeId.GunHit, point);
        }
    }

    /// <summary>弾の種類 → プレイログの内訳。どのモジュールで倒したかを残すため。</summary>
    private static DamageSource SourceOf(ShotKind kind)
    {
        return kind switch
        {
            ShotKind.Hitscan => DamageSource.GunShot,
            ShotKind.Spread => DamageSource.GunShotgun,
            ShotKind.Piercing => DamageSource.GunLaser,
            ShotKind.Homing => DamageSource.GunHoming,
            ShotKind.Explosive => DamageSource.GunExplosive,
            ShotKind.Lightning => DamageSource.GunLightning,
            _ => DamageSource.Unknown,
        };
    }

    /// <summary>有効なInStage中の銃弾命中だけを共通命中処理へ渡す。</summary>
    public void ReportShotHit(in HitContext ctx)
    {
        if (!_isActive || !isActiveAndEnabled)
            return;

        // この受け口は銃専用。WeaponKind が異なる報告は銃命中として扱わない。
        if (ctx.Weapon != WeaponKind.Gun)
            return;

        ApplyDamageTo(ctx.Target, ctx.Point, ctx.Normal, ctx.DealtDamage, ctx.Shot);
    }

    /// <summary>E-4 敵被弾エフェクトを出す弾の種類か。爆発・雷撃は専用エフェクトがあるので除外する。</summary>
    private static bool UsesHitEffect(ShotKind shotKind)
    {
        return shotKind != ShotKind.Explosive && shotKind != ShotKind.Lightning;
    }

    /// <summary>命中点で E-4 敵被弾エフェクトを再生する。Prefab は上限まで作って使い回す。</summary>
    private void SpawnHitEffect(Transform enemy, Vector3 point, Vector3 normal)
    {
        if (_hitEffectPrefab == null)
        {
            if (!_reportedMissingHitEffectPrefab)
            {
                _reportedMissingHitEffectPrefab = true;
                Debug.LogError(
                    "[GunWeapon] _hitEffectPrefab が未設定です。敵被弾演出を再生しません。",
                    this
                );
            }
            return;
        }

        // 敵と一緒に消えた子は枠ごと失われるので、先に外して枠を空け直す。
        _hitEffects.RemoveAll(candidate => candidate == null);

        EnemyHitEffect effect = null;
        foreach (EnemyHitEffect candidate in _hitEffects)
        {
            if (candidate != null && !candidate.IsPlaying)
            {
                effect = candidate;
                break;
            }
        }
        if (effect == null && _hitEffects.Count < MaxHitEffects)
        {
            GameObject go = Instantiate(_hitEffectPrefab).gameObject;
            go.name = $"E4 Enemy Hit Effect ({_hitEffects.Count})";
            go.hideFlags = HideFlags.HideAndDontSave;
            effect = go.GetComponent<EnemyHitEffect>();
            if (effect == null)
            {
                Destroy(go);
                return;
            }
            _hitEffects.Add(effect);
        }
        else if (effect == null)
        {
            effect = _hitEffects[_nextHitEffect];
            _nextHitEffect = (_nextHitEffect + 1) % MaxHitEffects;
        }
        if (effect == null)
            return;

        // 敵の子にして、敵と一緒に動かす。敵が無ければ銃の下に置く。
        effect.transform.SetParent(enemy != null ? enemy : transform, true);

        // 火花はローカルの +Z へ飛ぶので、表面の法線へ向けて再生する。
        Vector3 facing = normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;
        effect.transform.SetPositionAndRotation(
            point + facing * HitEffectSurfaceOffset,
            Quaternion.LookRotation(facing)
        );
        effect.Play();
    }

    private void StopHitEffects()
    {
        foreach (EnemyHitEffect effect in _hitEffects)
            if (effect != null)
                effect.Stop();
    }

    private void DestroyHitEffects()
    {
        foreach (EnemyHitEffect effect in _hitEffects)
        {
            if (effect == null)
                continue;
            effect.ClearGeneratedLayers();
            Destroy(effect.gameObject);
        }
        _hitEffects.Clear();
        _nextHitEffect = 0;
    }

    /// <summary>
    /// 狙いのビーム。InStage の間だけ出す。
    ///
    /// ★当たり判定と同じ Ray・同じマスクで引く。見えている線と実際の判定がズレると、
    ///   「当たっているように見えるのに当たらない」という最悪の切り分け不能状態になる。
    ///   逆に一致していれば、色が変わるかどうかでレイヤー設定の誤りまで一目で分かる。
    /// </summary>
    private void DrawAimBeam()
    {
        if (_beam == null)
        {
            return;
        }

        if (!_isActive || _muzzle == null)
        {
            _beam.enabled = false;
            return;
        }

        _beam.enabled = true;
        _beam.positionCount = 2;

        Vector3 origin = _muzzle.position;
        Vector3 end = origin + _muzzle.forward * _stats.Range;

        bool hitSomething = Physics.Raycast(
            new Ray(origin, _muzzle.forward),
            out RaycastHit hit,
            _stats.Range,
            _damageableMask
        );

        if (hitSomething)
        {
            end = hit.point;
        }

        _beam.SetPosition(0, origin);
        _beam.SetPosition(1, end);

        Color c = hitSomething ? _beamHitColor : _beamColor;
        _beam.startColor = c;
        _beam.endColor = c;
    }

    /// <summary>手前から順に並べ替えるための比較器。毎回 new しないよう static で持つ。</summary>
    private sealed class DistanceComparer : IComparer<RaycastHit>
    {
        public int Compare(RaycastHit a, RaycastHit b)
        {
            return a.distance.CompareTo(b.distance);
        }
    }

    /// <summary>伝播候補1件分。最寄り優先で選ぶために距離を持つ。</summary>
    private readonly struct ChainCandidate
    {
        public readonly IDamageable Target;
        public readonly Vector3 Point;
        public readonly float SqrDistance;

        public ChainCandidate(IDamageable target, Vector3 point, float sqrDistance)
        {
            Target = target;
            Point = point;
            SqrDistance = sqrDistance;
        }
    }

    /// <summary>伝播候補を距離順に並べる比較器。毎回 new しないよう static で持つ。</summary>
    private sealed class ChainDistanceComparer : IComparer<ChainCandidate>
    {
        public int Compare(ChainCandidate a, ChainCandidate b)
        {
            return a.SqrDistance.CompareTo(b.SqrDistance);
        }
    }
}
