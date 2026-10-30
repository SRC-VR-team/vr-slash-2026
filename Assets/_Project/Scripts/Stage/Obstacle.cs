using UnityEngine;

/// <summary>
/// 破壊可能な障害物（#59）。武器で壊せて、壊さないまま船が通過するとプレイヤーが被弾する。
/// 敵を追いながら障害物も処理する、という二重の負荷を作るのが目的。
/// 被弾はコンボ消失（#58）を伴うので、撃ち損ねの損失は二重になる。
///
/// ★プレイヤーへのダメージは IDamageable 経由。
///   通過対象は _passerLayers で絞り（#277）、型名やタグは見ない。
///   PlayerHitbox に TakeDamage を渡すだけで、敵の攻撃（#45）と完全に同じ経路になる。
///
/// ★Destroy しない。SetActive と enabled の切り替えだけで表現し、Restore() で元に戻す。
///   破棄すると ResetStage() で個別復元できなくなる。
///
/// ★Collider を2つに分ける理由（一番の落とし穴）
///   武器の Raycast に当たる Collider と、船の通過を検出する Collider は<b>レイヤーが違う</b>。
///   1つの GameObject には1つのレイヤーしか設定できないので、子に分ける。
///     HitBox   … Layer: Damageable。武器の Raycast が当たる
///     PassZone … Layer: StageTrigger、isTrigger。船が通る空間を覆う
///
/// ★OnTriggerEnter を<b>このルートで受けるには Rigidbody が要る</b>。
///   トリガーの通知は Collider を持つ GameObject（＝子の PassZone）に届くので、
///   ルートに Is Kinematic の Rigidbody（Use Gravity = OFF）を付けて、
///   子の Collider をルートに紐付ける必要がある。付け忘れるとこのメソッドは一度も呼ばれない。
/// </summary>
public sealed class Obstacle : MonoBehaviour, IDamageable, IThreat
{
    [Header("耐久と、通過されたときのダメージ")]
    [SerializeField]
    private float _maxHp = 30f;

    [SerializeField]
    private float _collisionDamage = 10f;

    [Header("見た目の差し替え")]
    [SerializeField]
    private GameObject _intactModel;

    [SerializeField]
    private GameObject _brokenModel;

    [Header("Collider（レイヤーを分けるため子に置く）")]
    [SerializeField]
    private Collider _hitBox;

    [SerializeField]
    private Collider _passZone;

    [Header("通過判定")]
    [SerializeField]
    private LayerMask _passerLayers = 1 << 8; // Player レイヤーは初期化子で名前から取得できないため番号で指定する（#277）。

    private float _hp;

    /// <summary>
    /// 【確定】障害物はコンボに数えない。
    /// 数えると、敵を無視して大きな障害物を撃ち続けるだけで 1.2 倍が成立してしまう。
    /// コンボは「敵との戦闘に対する報酬」という位置づけを保つ。
    /// </summary>
    public bool BuildsCombo => false;

    // ===== IThreat（#98）=====
    // ★2026-08-30 の設計変更で、脅威インジケーターの前方セグメントは障害物が担当する。
    //   敵は後ろから、障害物は前から来る、という住み分けを表示に出すためにここで名乗る。

    public Vector3 Position => transform.position;

    /// <summary>障害物は「構える」ことがないので常に false。緊急度は敵の予兆だけが持つ。</summary>
    public bool IsTelegraphing => false;

    private void Awake()
    {
        Restore();
    }

    private void OnDestroy()
    {
        // チャンクごと作り直される（#60）ときに、消えた障害物が残らないようにする。
        ThreatRegistry.Unregister(this);
    }

    public void TakeDamage(in DamageInfo info)
    {
        if (_hp <= 0f)
        {
            return;
        }

        _hp -= info.Amount;

        if (_hp <= 0f)
        {
            Break();
        }
    }

    /// <summary>
    /// 船が壊れていない障害物を通過した。
    /// ★相手が船かどうかは _passerLayers（既定は Player レイヤー）で絞る（#277）。
    ///   コード内で型名やタグを見ると Player 担当への依存が生まれる（StageTrigger #34 と同じ方針）。
    /// </summary>
    private void OnTriggerEnter(Collider other)
    {
        if ((_passerLayers.value & (1 << other.gameObject.layer)) == 0)
        {
            return;
        }

        if (_hp <= 0f)
        {
            return;
        }

        IDamageable target = other.GetComponentInParent<IDamageable>(); // = PlayerHitbox
        target?.TakeDamage(
            new DamageInfo(_collisionDamage, transform.position, Vector3.zero, DamageType.Obstacle)
        );

        // 通過後は消す。船の Collider が複数あると何度も当たるため。
        Break();
    }

    private void Break()
    {
        _hp = 0f;

        // 壊れた場所に波紋（#57）。障害物は水面上に立っているので大きめに。
        WaterRipples.Instance?.AddRipple(transform.position, 3f);

        SetColliders(false);
        SetModels(false);

        // 壊した障害物は脅威ではなくなる。インジケーターから消す。
        ThreatRegistry.Unregister(this);
    }

    /// <summary>
    /// ステージ開始時に Stage の Responder が全部呼ぶ（§5.6）。
    /// ★Destroy していないので、これだけで新品に戻る。
    /// </summary>
    public void Restore()
    {
        _hp = _maxHp;

        SetColliders(true);
        SetModels(true);

        ThreatRegistry.Register(this); // ★二重登録は Registry 側が弾く
    }

    private void SetColliders(bool enabled)
    {
        if (_hitBox != null)
        {
            _hitBox.enabled = enabled;
        }

        if (_passZone != null)
        {
            _passZone.enabled = enabled;
        }
    }

    private void SetModels(bool intact)
    {
        if (_intactModel != null)
        {
            _intactModel.SetActive(intact);
        }

        if (_brokenModel != null)
        {
            _brokenModel.SetActive(!intact);
        }
    }

    /// <summary>
    /// ★PassZone が見えないと置く位置を調整できない（DoD）。
    ///   船は速いので、薄い板だとフレーム間ですり抜ける。経路に沿って厚みを持たせること。
    /// </summary>
    private void OnDrawGizmos()
    {
        if (_passZone == null)
        {
            return;
        }

        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
        Gizmos.matrix = _passZone.transform.localToWorldMatrix;

        if (_passZone is BoxCollider box)
        {
            Gizmos.DrawWireCube(box.center, box.size);
        }
        else
        {
            Bounds b = _passZone.bounds;
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.DrawWireCube(b.center, b.size);
        }
    }
}
