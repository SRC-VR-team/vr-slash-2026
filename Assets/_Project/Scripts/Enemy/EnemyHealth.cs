using System;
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
public sealed class EnemyHealth
    : MonoBehaviour,
        IDamageable,
        IThreat,
        IStatusReceiver,
        IStatusAcceptor
{
    public static event Action<EnemyHealth, Vector3, Vector3> DamageOverTimeApplied;

    [Header("この敵の数値（HP / スコア / Exp など）")]
    [SerializeField]
    private EnemyData _data;

    [Header("攻撃予兆の判定に使う（#98）")]
    [SerializeField]
    private EnemyBrain _brain;

    [Header("被弾フラッシュ用。未設定なら子から探す")]
    [SerializeField]
    private EnemyView _view;

    [Header("死亡時の切断（#57）")]
    [SerializeField]
    private bool _cutOnDeath = true;

    [Tooltip("切る対象。MeshFilter を持つ子（Model）を指す。未設定なら子から探す")]
    [SerializeField]
    private Transform _cutTarget;

    [Tooltip(
        "部品が分かれたモデル（骨で動くものを含む）を丸ごと切るときに、そのモデルのルート（FBX）を指す。\n"
            + "設定すると、死んだ瞬間の姿勢で全部品を 1 つにまとめてから左右 2 つに切る（Cut Target は使わない）。\n"
            + "★FBX のインポート設定で Read/Write を ON にすること"
    )]
    [SerializeField]
    private Transform _cutModelRoot;

    [Tooltip("断面のマテリアル。null なら元のサブメッシュ 0 に含める")]
    [SerializeField]
    private Material _capMaterial;

    [Tooltip("断面が真っ赤なまま保つ秒数（CutSurface.shader のとき）")]
    [SerializeField, Min(0f)]
    private float _capHotSeconds = 0.1f;

    [Tooltip(
        "断面が赤熱から黒曜石になるまでの秒数（CutSurface.shader のとき）。破片の寿命より短くする"
    )]
    [SerializeField, Min(0.01f)]
    private float _capCoolSeconds = 1.5f;

    [Tooltip("破片を突き放す力")]
    [SerializeField]
    private float _separationImpulse = 2f;

    [Tooltip(
        "破片の当たり判定（箱）の大きさ。破片の大きさに対する割合。小さいほど船などに引っかかりにくい"
    )]
    [SerializeField, Range(0.1f, 1f)]
    private float _pieceColliderScale = 0.4f;

    [Tooltip("破片が他の物にめり込んだとき、押し出す速さの上限（m/s）。既定の 10 だと弾け飛ぶ")]
    [SerializeField, Min(0f)]
    private float _pieceMaxDepenetration = 1f;

    [Tooltip("破片を水面の上に浮かせておく秒数。過ぎたら重力で沈む。0 なら最初から沈む")]
    [SerializeField, Min(0f)]
    private float _pieceFloatSeconds = 0f;

    [Tooltip("浮いている間の空気抵抗。大きいほど離れる距離が短くなる")]
    [SerializeField, Min(0f)]
    private float _pieceFloatDamping = 2f;

    [Tooltip("破片が消えるまでの秒数。★付けないと Quest で increasing に重くなる")]
    [SerializeField]
    private float _pieceLifetime = 3f;

    //上の破片が消えるまでの秒数とは違い、銃で敵が死亡した場合の消えるまでの秒数となっている
    [Tooltip("敵が死んでから消えるまでの秒数")]
    [SerializeField]
    private float _deadLifetime = 3f;

    /// <summary>最後に受けたダメージ。切断平面をここから作る。</summary>
    private DamageInfo _lastHit;

    private bool _hasLastHit;

    private EnemySpawner _spawner;

    private float _hp;
    private int _waveId;
    private float _spawnedAt;

    // Destroy はフレーム終わりまで効かないので、同じフレームの追加ヒット
    // （貫通弾・複数ペレット）で Die() が二重に走らないよう自分で落とす。
    private bool _isAlive = true;

    // Shocked の終了時刻。再付与時は現在時刻から Duration を作り直す。
    private float _shockUntil;

    // DoT は敵側で持続させる。武器やモジュールは敵への参照を保持しない。
    private bool _dotActive;
    private float _dotUntil;
    private float _dotNextTick;
    private float _dotDamagePerTick;
    private float _dotInterval;
    private Vector3 _dotLocalPoint;
    private Vector3 _dotLocalNormal;

    private void Awake()
    {
        _spawnedAt = Time.time;
        ThreatRegistry.Register(this);

        if (_view == null)
        {
            _view = GetComponentInChildren<EnemyView>(true);
        }

        // 切る対象は MeshFilter を持つ子（Model）。★ルートを指してはいけない。
        if (_cutTarget == null)
        {
            MeshFilter filter = GetComponentInChildren<MeshFilter>(true);
            if (filter != null)
            {
                _cutTarget = filter.transform;
            }
        }

        if (_data == null)
        {
            Debug.LogWarning(
                $"[EnemyHealth] {name} に EnemyData が未設定です。HP 0 で生成されます。",
                this
            );
        }
    }

    private void OnEnable()
    {
        // 無効化・再有効化や再利用時に、前の敵へ付与した状態を引き継がない。
        _shockUntil = 0f;
        ResetDamageOverTime();
    }

    private void OnDisable()
    {
        _shockUntil = 0f;
        ResetDamageOverTime();
    }

    private void OnDestroy()
    {
        ThreatRegistry.Unregister(this);
    }

    private void Start()
    {
        _hp = _data != null ? _data.Hp : 0f;
    }

    private void Update()
    {
        if (!_dotActive || !_isAlive)
        {
            return;
        }

        if (
            _dotInterval <= 0f
            || float.IsNaN(_dotInterval)
            || float.IsInfinity(_dotInterval)
            || _dotDamagePerTick <= 0f
            || float.IsNaN(_dotDamagePerTick)
            || float.IsInfinity(_dotDamagePerTick)
        )
        {
            ResetDamageOverTime();
            return;
        }

        float now = Time.time;
        const float boundaryEpsilon = 0.0001f;
        while (
            _dotActive
            && _isAlive
            && now >= _dotNextTick
            && _dotNextTick <= _dotUntil + boundaryEpsilon
        )
        {
            Vector3 dotPoint = transform.TransformPoint(_dotLocalPoint);
            TakeDamage(
                new DamageInfo(
                    _dotDamagePerTick,
                    dotPoint,
                    transform.TransformDirection(_dotLocalNormal).normalized,
                    DamageType.Sword,
                    DamageSource.SwordDoT
                )
            );

            // ★専用のヒット音が無い攻撃だけ EnemyDamaged を鳴らす（銃・斬撃・爆発・雷撃と重ねない）。
            GameManager.Instance?.RequestSe(SeId.EnemyDamaged, dotPoint);

            // SwordWeapon と同じく、実際に敵へ入った DoT Tick だけをコンボに数える。
            if (BuildsCombo)
            {
                GameManager.Instance?.ReportHitLanded(DamageType.Sword);
            }

            _dotNextTick += _dotInterval;
        }

        if (!_isAlive || now >= _dotUntil + boundaryEpsilon)
        {
            ResetDamageOverTime();
        }
    }

    public void TakeDamage(in DamageInfo info)
    {
        if (!_isAlive)
        {
            return;
        }

        _hp -= info.Amount;

        // 切断平面の材料。★Die() の時点では info が手元に無いので、ここで覚えておく。
        _lastHit = info;
        _hasLastHit = true;

        // ★当たった手応え。実機では発砲音も弾道も無いので、
        //   撃てているかを伝えているのは今のところこれだけ（#38 #39）。
        if (_view != null)
        {
            _view.PlayHit();
        }

        // 着弾点に波紋（#57）。★水面が無いシーンでは Instance が null なので何も起きない。
        WaterRipples.Instance?.AddRipple(info.Point);

        if (_hp <= 0f)
        {
            Die(info);
        }
    }

    /// <summary>撃破済みの敵は状態異常を受け付けない（ApplyDamageOverTime の拒否条件と合わせる）。</summary>
    public bool CanReceiveStatus(StatusKind kind)
    {
        return _isAlive;
    }

    public void ApplyStatus(in StatusInfo info)
    {
        if (info.Kind == StatusKind.DamageOverTime)
        {
            ApplyDamageOverTime(info);
            return;
        }

        if (info.Kind != StatusKind.Shocked)
        {
            return;
        }

        // 再付与は残りを加算せず、現在時刻から Duration を設定し直す。
        _shockUntil = Time.time + Mathf.Max(0f, info.Duration);
    }

    private void ApplyDamageOverTime(in StatusInfo info)
    {
        if (
            !_isAlive
            || info.TickInterval <= 0f
            || info.Duration <= 0f
            || float.IsNaN(info.TickInterval)
            || float.IsInfinity(info.TickInterval)
            || float.IsNaN(info.Duration)
            || float.IsInfinity(info.Duration)
            || info.AmountPerSecond <= 0f
            || float.IsNaN(info.AmountPerSecond)
            || float.IsInfinity(info.AmountPerSecond)
        )
        {
            return;
        }

        float damagePerTick = info.AmountPerSecond * info.TickInterval;
        if (damagePerTick <= 0f || float.IsNaN(damagePerTick) || float.IsInfinity(damagePerTick))
        {
            return;
        }

        float now = Time.time;
        bool wasActive = _dotActive;
        _dotActive = true;
        _dotUntil = now + info.Duration;
        _dotDamagePerTick = damagePerTick;
        _dotInterval = info.TickInterval;

        // 再付与では周期をリセットせず、現在のTick予定を維持する。
        if (!wasActive)
        {
            _dotNextTick = now + _dotInterval;
        }

        // DoT死亡時の切断面は、敵の移動に追従するようローカル座標で保持する。
        Vector3 point = _hasLastHit ? _lastHit.Point : transform.position;
        Vector3 normal =
            _hasLastHit && _lastHit.Normal.sqrMagnitude > 0.000001f
                ? _lastHit.Normal.normalized
                : Vector3.up;
        _dotLocalPoint = transform.InverseTransformPoint(point);
        _dotLocalNormal = transform.InverseTransformDirection(normal).normalized;
        DamageOverTimeApplied?.Invoke(this, point, normal);
    }

    private void ResetDamageOverTime()
    {
        _dotActive = false;
        _dotUntil = 0f;
        _dotNextTick = 0f;
        _dotDamagePerTick = 0f;
        _dotInterval = 0f;
        _dotLocalPoint = default;
        _dotLocalNormal = default;
    }

    /// <summary>Shocked 状態の敵か。</summary>
    public bool IsShocked => Time.time < _shockUntil;

    /// <summary>現在のHP。Sandbox検証の読み取り用。</summary>
    public float CurrentHp => _hp;

    /// <summary>DoTが有効か。Sandbox検証の読み取り用。</summary>
    public bool IsDamageOverTimeActive => _dotActive;

    /// <summary>DoTの残り時間。Sandbox検証の読み取り用。</summary>
    public float DamageOverTimeRemaining => _dotActive ? Mathf.Max(0f, _dotUntil - Time.time) : 0f;

    /// <summary>敵はコンボに数える（障害物 #59 とプレイヤー #41 は false）。</summary>
    public bool BuildsCombo => true;

    public Vector3 Position => transform.position;

    /// <summary>攻撃の構え中か。EnemyBrain の状態をそのまま見る（#98）。</summary>
    public bool IsTelegraphing => _brain != null && _brain.State == EnemyBrain.EnemyState.Attack;

    /// <summary>プレイヤーが倒した。AliveSeconds は難易度調整の指標になる（#64）。</summary>
    private void Die(in DamageInfo info)
    {
        _isAlive = false;
        ResetDamageOverTime();

        int score = _data != null ? _data.Score : 0;
        int exp = _data != null ? _data.Exp : 0;
        float aliveSeconds = Time.time - _spawnedAt;

        // 追跡・攻撃を止める（Brain が Dead に入る）。
        _brain?.NotifyDead();

        GameManager.Instance?.ReportEnemyDefeated(
            new EnemyDefeatedInfo(
                score,
                exp,
                transform.position,
                _waveId,
                aliveSeconds,
                info.Type,
                info.Source
            )
        );
        _spawner?.NotifyDead(this, _waveId);

        // 撃破は被弾より大きく波立てる（#57）。
        WaterRipples.Instance?.AddRipple(transform.position, 2.5f);
        if (info.Type == DamageType.Sword)
        {
            CutIntoPieces();
        }

        Destroy(gameObject, _deadLifetime);
    }

    /// <summary>
    /// 死亡時に本体を切断して破片にする（#57）。
    ///
    /// 平面は最後に受けたダメージの Point と Normal から作る。
    /// ★DamageInfo.Normal は「この一撃で割れる面の法線」という規約なので、
    ///   ここは<b>武器の種類を知らないまま</b>、渡された面で切るだけでよい。
    ///   剣なら刃が薙いだ面（SwordWeapon.CutPlane）、銃なら着弾面が入ってくる。
    /// </summary>
    /// <summary>メッシュ 1 つのモデル（グレーボックス等）を切る。塊ごとに破片になる。</summary>
    private GameObject[] CutSingleMesh(Plane plane)
    {
        if (_cutTarget == null)
        {
            return null;
        }

        return MeshCut.Cut(_cutTarget.gameObject, plane, _capMaterial);
    }

    /// <summary>
    /// 部品が分かれたモデルを丸ごと切る。死んだ瞬間の姿勢で全部品を 1 つに焼き付け、
    /// 元のモデルは隠してから、左右 2 つの破片に切る。
    /// ★部品の数だけ破片が飛び散らないよう、塊ごとには分けない（splitComponents: false）。
    /// </summary>
    private GameObject[] CutWholeModel(Plane plane)
    {
        GameObject baked = CutMeshBaker.Bake(_cutModelRoot, $"{name}_Baked");
        if (baked == null)
        {
            return null;
        }

        // ★焼いたメッシュは実行時に作った物なので、自分で捨てる（GameObject を消しても残る）。
        Mesh bakedMesh = baked.GetComponent<MeshFilter>().sharedMesh;

        GameObject[] pieces = MeshCut.Cut(baked, plane, _capMaterial, splitComponents: false);
        Destroy(bakedMesh); // 破片は MeshCut が作った別のメッシュを持っているので、もう要らない

        if (pieces == null)
        {
            // 平面がモデルを横切らなかった。焼いた物を捨てて、元のモデルのまま消える。
            Destroy(baked);
            return null;
        }

        // 切れたので元のモデルを隠す（破片が同じ見た目を引き継いでいる）。焼いた物は MeshCut が消す。
        _cutModelRoot.gameObject.SetActive(false);

        // ★見えない当たり判定を残さない（グレーボックスでも、切断で Model ごと Collider が消えていた）。
        //   破片の Collider はこのあと付けるので、ここで止まるのは本体側だけ。
        foreach (Collider body in GetComponentsInChildren<Collider>())
        {
            body.enabled = false;
        }

        return pieces;
    }

    private void CutIntoPieces()
    {
        if (!_cutOnDeath || !_hasLastHit)
        {
            return;
        }

        Plane plane = new Plane(_lastHit.Normal, _lastHit.Point);

        GameObject[] pieces = _cutModelRoot != null ? CutWholeModel(plane) : CutSingleMesh(plane);
        if (pieces == null)
        {
            return; // 平面がメッシュを横切っていない。切らずに普通に消える
        }

        var pieceColliders = new List<Collider>(pieces.Length);

        foreach (GameObject piece in pieces)
        {
            // ★親から外す。MeshCut は元オブジェクトの親（＝この敵のルート）に破片を作るので、
            //   このあとの Destroy(gameObject) で破片ごと消えてしまう。
            piece.transform.SetParent(null, true);

            // ★当たり判定は、船の甲板や壁をすり抜けないためだけにある。破片は二度と斬らない・撃たない
            //   （武器は Damageable レイヤーしか見ない）ので、形を合わせず、破片より小さい箱で済ませる。
            BoxCollider col = piece.AddComponent<BoxCollider>();
            Bounds local = piece.GetComponent<MeshFilter>().sharedMesh.bounds;
            col.center = local.center;
            col.size = local.size * _pieceColliderScale;
            pieceColliders.Add(col);

            Rigidbody rb = piece.AddComponent<Rigidbody>();
            rb.maxDepenetrationVelocity = _pieceMaxDepenetration;

            // 断面が冷えるまで水面の上で漂わせる。★重力のままだと、すぐ水の中へ沈んで断面が見えない。
            if (_pieceFloatSeconds > 0f)
            {
                piece
                    .AddComponent<CutPieceFloat>()
                    .Begin(rb, _pieceFloatSeconds, _pieceFloatDamping);
            }

            MeshRenderer pieceRenderer = piece.GetComponent<MeshRenderer>();

            // 断面を赤熱 → 黒曜石へ冷ます。★MeshCut は断面を最後のサブメッシュにする。
            if (_capMaterial != null)
            {
                piece
                    .AddComponent<CutSurfaceCooling>()
                    .Begin(
                        pieceRenderer.sharedMaterials.Length - 1,
                        _capHotSeconds,
                        _capCoolSeconds
                    );
            }

            // 断面のどちら側にあるかで突き放す向きを決める（破片が何個でも成り立つ）。
            Vector3 center = pieceRenderer.bounds.center;
            Vector3 dir = plane.GetDistanceToPoint(center) >= 0f ? plane.normal : -plane.normal;
            rb.AddForce(dir * _separationImpulse, ForceMode.Impulse);

            // ★寿命を必ず付ける。付けないと破片が積み上がって実機が重くなる。
            Destroy(piece, _pieceLifetime);
        }

        // ★破片どうしはぶつけない。斜めに切ると左右の破片の箱は大きく重なり、
        //   物理が重なりを押し出そうとして破片が弾け飛ぶ。
        for (int i = 0; i < pieceColliders.Count; i++)
        {
            for (int j = i + 1; j < pieceColliders.Count; j++)
            {
                Physics.IgnoreCollision(pieceColliders[i], pieceColliders[j]);
            }
        }
    }

    /// <summary>
    /// 倒していない敵の掃除（#43 の DespawnAll から呼ぶ）。
    /// <b>Die() を通さない。</b>通すと倒していない敵で加点される。
    /// </summary>
    public void DespawnSilently()
    {
        _isAlive = false;
        ResetDamageOverTime();
        Destroy(gameObject);
    }

    public void Bind(EnemySpawner spawn, int waveId)
    {
        _waveId = waveId;
        _spawner = spawn;
    }
}
