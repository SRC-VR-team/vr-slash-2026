using UnityEngine;

public sealed class ChargeModule : MonoBehaviour, IWeaponModule
{
    [Header("チャージ")]
    [SerializeField, Min(0.01f)]
    private float _firstStageSeconds = 1f;

    [SerializeField, Min(0.01f)]
    private float _maximumChargeSeconds = 2f;

    [SerializeField]
    private ChargeSlashProjectile _projectilePrefab;

    [Header("段階1")]
    [SerializeField, Min(0f)]
    private float _stageOneDamage = 40f;

    [SerializeField, Min(0f)]
    private float _stageOneDistance = 20f;

    [Header("段階2")]
    [SerializeField, Min(0f)]
    private float _stageTwoDamage = 80f;

    [SerializeField, Min(0f)]
    private float _stageTwoDistance = 30f;

    [Header("飛び斬撃")]
    [SerializeField, Min(0.01f)]
    private float _projectileSpeed = 30f;

    [SerializeField, Min(0f)]
    private float _projectileRadius = 1f;

    [SerializeField]
    private LayerMask _damageableMask = 1 << 6;

    [Tooltip(
        "振り始めから何フレーム分の刃の動きで振りの面を決めるか。振り始めの瞬間は振りかぶりの途中で、面がまだ定まらない"
    )]
    [SerializeField, Min(1)]
    private int _planeSampleTicks = 4;

    [Header("向きと位置の調整")]
    [Tooltip("飛ぶ方向を軸に三日月を回す角度（度）。全体的に傾いて見えるときに使う")]
    [SerializeField, Range(-180f, 180f)]
    private float _rollOffsetDegrees;

    [Tooltip(
        "振りの面を、近いほうの水平・垂直へ寄せる割合。0 は振ったまま、1 は水平か垂直のどちらかに固定"
    )]
    [SerializeField, Range(0f, 1f)]
    private float _axisSnapBlend;

    [Tooltip(
        "発射位置を刃のどこにするか。0 は根元、1 は刃先。\n_spawnDistance が 0 より大きいときは、この点の「高さ」だけを使う"
    )]
    [SerializeField, Range(0f, 1f)]
    private float _spawnTipBlend;

    [Tooltip(
        "プレイヤーの中心（頭の真下）から、飛ぶ方向へこの距離（m）進んだ所から出す。高さは振った刃の高さ。\n0 なら振った刃の位置からそのまま出す。★この距離より手前の敵には飛び斬撃は当たらない（剣そのものは当たる）"
    )]
    [SerializeField, Min(0f)]
    private float _spawnDistance = 2f;

    [Tooltip("発射位置からさらにずらす量（m）。PlayerRig のローカル座標（X 右、Y 上、Z 正面）")]
    [SerializeField]
    private Vector3 _spawnOffset;

    [Header("飛ぶ方向（振っている間に刃が向いていた方向の平均）")]
    [Tooltip(
        "true：振り終わりで撃つ。振り全体から狙いを決めるので正確だが、振り抜くまで待つ\nfalse：振り始めから _planeSampleTicks フレームで撃つ。早いが、振りかぶりの位置が混ざりやすい"
    )]
    [SerializeField]
    private bool _fireOnSwingEnd = true;

    [Tooltip(
        "上下の角度の上限（度）。0 なら常に水平に飛ぶ。振り下ろしで水面に刺さらないように抑える"
    )]
    [SerializeField, Range(0f, 45f)]
    private float _maxPitchDegrees;

    [Tooltip(
        "平均した刃の向き（m）の水平成分がこれより短いと、向きが定まらないので見ている方向に飛ばす。\n刃が上下にしか動かなかった振りなどで起きる"
    )]
    [SerializeField, Min(0f)]
    private float _minAimDistance = 0.1f;

    private PlayerInput _input;
    private Transform _playerRig;
    private SwordChargeEffect _chargeEffect;
    private SwordSwingDetector _swingDetector;
    private float _chargeSeconds;
    private bool _wasCharging;
    private bool _isActive;

    // 振り始めで発射を予約し、数フレーム分の刃の動きから振りの面を求めてから撃つ。
    private int _pendingStage;
    private int _sampledTicks;
    private Vector3 _sampledNormal;
    private Vector3 _sampledVelocity;

    // 狙いの材料。振っている間の刃の位置を、刃先の速さで重みづけして足していく
    // （速く振り抜いた所ほど「狙った場所」とみなす。振りかぶりのゆっくりした動きは効きにくい）。
    private Vector3 _tipSum;
    private Vector3 _rootSum;
    private float _weightSum;

    public float ChargeSeconds => _chargeSeconds;
    public int ChargeStage
    {
        get
        {
            float maximum = Mathf.Max(0.01f, _maximumChargeSeconds);
            float firstStage = Mathf.Clamp(_firstStageSeconds, 0.01f, maximum);
            return _chargeSeconds >= maximum ? 2
                : _chargeSeconds >= firstStage ? 1
                : 0;
        }
    }

    public void OnAttach(IWeaponHost host)
    {
        _input = host.Transform.root.GetComponentInChildren<PlayerInput>();
        _playerRig = _input != null ? _input.transform : host.Transform.root;
        _chargeEffect = GetComponentInChildren<SwordChargeEffect>(true);

        UnsubscribeSwing();
        _swingDetector = host.Transform.GetComponentInChildren<SwordSwingDetector>(true);
        if (_swingDetector != null)
        {
            _swingDetector.OnSwingTick += HandleSwingTick;
            _swingDetector.OnSwingEnded += HandleSwingEnded;
        }
    }

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        _isActive = GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage;
    }

    /// <summary>溜めは InStage の間だけ。外れたら溜めた秒数と演出を捨てる。</summary>
    private void HandlePhaseChanged(GamePhase previous, GamePhase next)
    {
        _isActive = next == GamePhase.InStage;
        if (!_isActive)
            ResetCharge();
    }

    private void Update()
    {
        bool charging = _isActive && _input != null && _input.ChargeHeld;
        if (!charging)
        {
            if (_wasCharging)
                StopChargeSe();
            if (_wasCharging && _chargeEffect != null)
                _chargeEffect.Stop();
            _chargeSeconds = 0f;
            _wasCharging = false;
            return;
        }

        float maximum = Mathf.Max(0.01f, _maximumChargeSeconds);
        if (!_wasCharging)
        {
            // 溜めている間ずっと鳴らす。剣に付いていく（このモジュールは剣のソケットの子）。
            GameManager.Instance?.RequestSeLoop(SeId.SwordCharge, this, transform);
        }
        if (!_wasCharging && _chargeEffect != null)
            _chargeEffect.PlayCharge(maximum);
        _chargeSeconds = Mathf.Min(maximum, _chargeSeconds + Time.deltaTime);
        _wasCharging = true;
        if (_chargeEffect != null && !_chargeEffect.IsPlaying)
            _chargeEffect.PlayCharge(maximum);
    }

    public void OnSwing(in FireContext ctx)
    {
        int stage = ChargeStage;
        if (!_isActive || stage == 0)
            return;

        if (_chargeEffect != null)
            _chargeEffect.PlayCompletion();

        // 溜めを使い切ったので溜め音を止める（ボタンを押したままなら次の Update で溜め直しになる）。
        StopChargeSe();
        _chargeSeconds = 0f;
        _wasCharging = false;

        if (_swingDetector == null)
        {
            // 振りの毎フレームが取れないときは、振り始めの情報だけで撃つ。
            Fire(
                stage,
                ctx.Origin,
                ctx.Origin,
                AimDirection(ctx.Origin, ctx.Origin),
                ctx.SwingDirection,
                Vector3.Cross(ctx.Direction, ctx.SwingDirection)
            );
            return;
        }

        _pendingStage = stage;
        _sampledTicks = 0;
        _sampledNormal = Vector3.zero;
        _sampledVelocity = Vector3.zero;
        _tipSum = Vector3.zero;
        _rootSum = Vector3.zero;
        _weightSum = 0f;
    }

    private void HandleSwingTick(SwordSwing swing)
    {
        if (_pendingStage == 0)
            return;

        // 三日月の傾き：振り始めの数フレームだけで決める（振り抜いた後の戻りを混ぜない）。
        // 刃（根元→刃先）と刃先の速度が張る面が、刃が実際に掃いた面。
        // 外積の大きさは速さに比例するので、足し合わせると速いフレームほど強く効く。
        if (_sampledTicks < _planeSampleTicks)
        {
            _sampledNormal += Vector3.Cross(swing.BladeDirection, swing.TipVelocity);
            _sampledVelocity += swing.TipVelocity;
        }
        _sampledTicks++;

        // 狙い：振っている間ずっと貯める。
        float weight = swing.TipVelocity.magnitude;
        _tipSum += swing.TipPosition * weight;
        _rootSum += swing.RootPosition * weight;
        _weightSum += weight;

        if (!_fireOnSwingEnd && _sampledTicks >= _planeSampleTicks)
            FirePending(swing.RootPosition, swing.TipPosition);
    }

    private void HandleSwingEnded()
    {
        // 規定フレームに届く前に振りが終わっても、溜めたぶんは撃つ。
        if (
            _pendingStage != 0
            && _swingDetector != null
            && _swingDetector.BladeRoot != null
            && _swingDetector.BladeTip != null
        )
        {
            FirePending(_swingDetector.BladeRoot.position, _swingDetector.BladeTip.position);
        }
        _pendingStage = 0;
    }

    /// <summary>
    /// 予約していた発射を実行する。刃の位置は「振っている間の重心」を使う。
    /// 重心が取れない（刃がほとんど動いていない）ときだけ、渡された今の刃の位置を使う。
    /// </summary>
    private void FirePending(Vector3 rootPosition, Vector3 tipPosition)
    {
        int stage = _pendingStage;
        _pendingStage = 0;

        if (_weightSum > 0.0001f)
        {
            rootPosition = _rootSum / _weightSum;
            tipPosition = _tipSum / _weightSum;
        }

        Fire(
            stage,
            rootPosition,
            tipPosition,
            AimDirection(rootPosition, tipPosition),
            _sampledVelocity,
            _sampledNormal
        );
    }

    /// <summary>
    /// 飛ぶ方向 = 刃先の重心 − 鍔元の重心。
    /// 重みが同じなので、これは「振っている間に刃（鍔元 → 刃先）が向いていた方向を、
    /// 刃先の速さで重みづけして平均したもの」と同じになる。
    ///
    /// ★体のどこに手があるか（頭との距離・持ち手側への寄り）に左右されない。
    ///   頭 → 手元のような短い向きは、振り抜きで手が体の横や後ろに来ると大きく回ってしまう。
    /// ★刃は必ず鍔元 → 刃先を向くので、前後の確認は要らない。
    /// ★刃先は鍔元から刃の軸（Root の +Y）上に置くこと。反りに合わせて軸から外すと、
    ///   その分だけ刃の向きがずれ、平均した向きも横へ流れる。
    /// </summary>
    private Vector3 AimDirection(Vector3 rootTarget, Vector3 tipTarget)
    {
        Vector3 up = _playerRig != null ? _playerRig.up : Vector3.up;
        Vector3 blade = tipTarget - rootTarget;
        Vector3 flat = Vector3.ProjectOnPlane(blade, up);
        if (flat.magnitude < _minAimDistance)
            return FallbackDirection(up);
        flat.Normalize();

        float pitchDegrees =
            Mathf.Asin(Mathf.Clamp(Vector3.Dot(blade.normalized, up), -1f, 1f)) * Mathf.Rad2Deg;
        float pitch =
            Mathf.Clamp(pitchDegrees, -_maxPitchDegrees, _maxPitchDegrees) * Mathf.Deg2Rad;
        return flat * Mathf.Cos(pitch) + up * Mathf.Sin(pitch);
    }

    /// <summary>
    /// 発射位置。プレイヤーの中心から飛ぶ方向へ _spawnDistance 進んだ所に、振った刃の高さで出す。
    ///
    /// ★中心は頭の真下を使う。PlayerRig の原点は遊んでいる場所（ルームスケールで歩いた位置）と
    ///   ずれるが、頭は実際に体がある場所に付いてくる。
    /// </summary>
    private Vector3 SpawnPoint(Vector3 bladePoint, Vector3 travel)
    {
        if (_spawnDistance <= 0f)
            return bladePoint;

        Vector3 up = _playerRig.up;
        Transform head = PlayerRegistry.Head;
        Vector3 center = head != null ? head.position : _playerRig.position;

        Vector3 flatTravel = Vector3.ProjectOnPlane(travel, up);
        if (flatTravel.sqrMagnitude < 0.0001f)
            return bladePoint;
        flatTravel.Normalize();

        // 水平位置は中心から _spawnDistance 先、高さは振った刃の高さにそろえる。
        Vector3 point = center + flatTravel * _spawnDistance;
        return point + up * Vector3.Dot(bladePoint - point, up);
    }

    /// <summary>狙いが定まらないときは、見ている方向（水平）。頭が取れなければ船の正面。</summary>
    private Vector3 FallbackDirection(Vector3 up)
    {
        Transform head = PlayerRegistry.Head;
        if (head != null)
        {
            Vector3 look = Vector3.ProjectOnPlane(head.forward, up);
            if (look.sqrMagnitude > 0.0001f)
                return look.normalized;
        }

        return _playerRig != null ? _playerRig.forward : Vector3.forward;
    }

    private void Fire(
        int stage,
        Vector3 rootPosition,
        Vector3 tipPosition,
        Vector3 travel,
        Vector3 swingDirection,
        Vector3 swingPlaneNormal
    )
    {
        if (_projectilePrefab == null || _playerRig == null)
            return;

        Vector3 origin =
            SpawnPoint(Vector3.Lerp(rootPosition, tipPosition, _spawnTipBlend), travel)
            + _playerRig.TransformVector(_spawnOffset);
        ChargeSlashProjectile projectile = Instantiate(
            _projectilePrefab,
            origin,
            Quaternion.identity
        );
        projectile.Launch(
            travel,
            swingDirection,
            AdjustPlaneNormal(swingPlaneNormal, travel),
            stage == 1 ? _stageOneDamage : _stageTwoDamage,
            stage == 1 ? _stageOneDistance : _stageTwoDistance,
            _projectileSpeed,
            _projectileRadius,
            _damageableMask
        );

        GameManager.Instance?.RequestSe(SeId.ChargedSlash, origin);
    }

    private void StopChargeSe()
    {
        GameManager.Instance?.StopSeLoop(SeId.SwordCharge, this);
    }

    /// <summary>
    /// 振りの面の法線に、Inspector の調整（水平・垂直への吸着、飛ぶ方向まわりの回転）をかける。
    /// 面は法線の符号を問わないので、吸着先は法線に近い側の符号を選ぶ。
    /// </summary>
    private Vector3 AdjustPlaneNormal(Vector3 normal, Vector3 travel)
    {
        Vector3 axis = travel.normalized;
        Vector3 inPlane = Vector3.ProjectOnPlane(normal, axis);
        if (inPlane.sqrMagnitude < 0.000001f || axis.sqrMagnitude < 0.000001f)
            return normal;
        inPlane.Normalize();

        if (_axisSnapBlend > 0f)
        {
            // 水平な振りの法線は上向き、垂直な振りの法線は横向き。
            Vector3 horizontalNormal = Vector3.ProjectOnPlane(_playerRig.up, axis);
            if (horizontalNormal.sqrMagnitude > 0.000001f)
            {
                horizontalNormal.Normalize();
                Vector3 verticalNormal = Vector3.Cross(axis, horizontalNormal);
                float toHorizontal = Vector3.Dot(inPlane, horizontalNormal);
                float toVertical = Vector3.Dot(inPlane, verticalNormal);
                Vector3 snapped =
                    Mathf.Abs(toHorizontal) >= Mathf.Abs(toVertical)
                        ? horizontalNormal * Mathf.Sign(toHorizontal)
                        : verticalNormal * Mathf.Sign(toVertical);
                inPlane = Vector3.Slerp(inPlane, snapped, _axisSnapBlend);
            }
        }

        return Quaternion.AngleAxis(_rollOffsetDegrees, axis) * inPlane;
    }

    private void UnsubscribeSwing()
    {
        if (_swingDetector == null)
            return;

        _swingDetector.OnSwingTick -= HandleSwingTick;
        _swingDetector.OnSwingEnded -= HandleSwingEnded;
        _swingDetector = null;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        _isActive = false;
        ResetCharge();
    }

    private void ResetCharge()
    {
        // SePlayer も持ち主が無効になったループを止めるが、止める依頼もはっきり出しておく。
        if (_wasCharging)
            StopChargeSe();
        _chargeSeconds = 0f;
        _wasCharging = false;
        _pendingStage = 0;
        if (_chargeEffect != null)
            _chargeEffect.Stop();
    }

    private void OnDestroy()
    {
        UnsubscribeSwing();
    }
}
