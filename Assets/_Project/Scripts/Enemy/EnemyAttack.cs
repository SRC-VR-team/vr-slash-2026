using UnityEngine;

/// <summary>
/// 敵の攻撃（#45）。距離閾値 → 予兆（telegraph）→ 判定 → クールダウン。
///
/// 分業：
///   EnemyBrain … 今どの状態か決める
///   EnemyAttack … 攻撃の進行を管理し、当たり判定を取る（このクラス）
///   EnemyView  … 見た目（Animator の再生）
///
/// ★進行の時刻は<b>すべてアニメーションクリップが持つ</b>。このクラスは秒数を数えない。
///   Telegraphing.anim → Attack.anim と再生され、Attack.anim に打った Animation Event が
///   OnAttackHitFrame / OnAttackEnd を呼ぶ。
///   Animation Event は Animator と同じ GameObject のコンポーネントにしか届かないので、
///   このクラスは Animator と同じ GameObject（EnemyGrunt のルート）に置くこと。
///
/// ★このクラスは自分から状態を変えない。Brain が CanAttack を見て Attack に入れ、
///   BeginAttack を1回だけ呼ぶ。抜けるのも Brain が IsAttacking を見て決める。
/// </summary>
public sealed class EnemyAttack : MonoBehaviour
{
    [Header("数値（攻撃力・射程・間隔）")]
    [SerializeField]
    private EnemyData _data;

    [Header("判定が拾うレイヤー")]
    [SerializeField]
    private LayerMask _targetMask;

    [Header("見た目")]
    [SerializeField]
    private EnemyView _view;

    [Header("敵の状態")]
    [SerializeField]
    private EnemyHealth _health;

    [Header("判定の中心。未設定ならこの GameObject の位置")]
    [SerializeField]
    private Transform _centerAttackPoint;

    /// <summary>
    /// OnAttackEnd が来なかったときに攻撃を強制終了するまでの秒数。
    /// ★イベントは遷移の中断・打ち忘れ・関数名のミスで簡単に飛ばなくなる。
    ///   そのとき敵は Attack のまま永久に固まるので、この保険だけは外さない。
    ///   クリップ全体（予兆＋攻撃）より十分長い値にする。
    /// </summary>
    [Header("イベントが来なかったときの保険（秒）")]
    [SerializeField]
    private float _attackTimeout = 3f;

    /// <summary>前回の攻撃が終わってからの経過秒。クールダウンの唯一の持ち主。</summary>
    private float _elapsedTime;

    private bool _isAttacking;

    /// <summary>この振りで既に当てたか。★クリップが繰り返しても2回入れないため。</summary>
    private bool _hasHitThisSwing;

    /// <summary>保険タイマーの残り秒。</summary>
    private float _timeoutLeft;

    /// <summary>判定と射程の中心。未設定でも落ちないようにここで吸収する。</summary>
    private Transform Center => _centerAttackPoint != null ? _centerAttackPoint : transform;

    /// <summary>
    /// いま攻撃を始められるか。EnemyBrain が Chase → Attack を決めるときに読む。
    /// ★射程の判定はここ1箇所だけ。他所で距離を測らない。
    /// </summary>
    ///
    ///
    public bool CanAttack
    {
        get
        {
            if (_isAttacking || _data == null)
            {
                return false;
            }

            // Shocked 中は新しい攻撃を開始できない。 Sandbox などで参照が
            // 未設定の場合は、EnemyHealth 不在時の挙動を変えない。
            if (_health != null && _health.IsShocked)
            {
                return false;
            }

            if (_elapsedTime < _data.AttackInterval)
            {
                return false;
            }

            Transform player = PlayerRegistry.Player;
            if (player == null)
            {
                return false; // Sandbox でプレイヤーが居なくても落ちない
            }

            float range = _data.Range;
            float sqr = (player.position - Center.position).sqrMagnitude;
            if (sqr >= range * range)
            {
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// 攻撃の一連が終わっていないか。EnemyBrain が Attack → Chase に戻す判断材料。
    /// ★予兆を出した以上は振り切る。途中で Chase に戻さないためにこれを見せている。
    /// </summary>
    public bool IsAttacking => _isAttacking;

    /// <summary>
    /// EnemyBrain が Attack 状態に入った瞬間に1回だけ呼ぶ。
    /// ★二重起動はここで弾く。呼ぶ側は相手の事情を知らなくてよい。
    /// </summary>
    public void BeginAttack()
    {
        if (_isAttacking)
        {
            return;
        }

        Debug.Log("[Attack] BeginAttack。Animator にトリガーを渡します", this); // 切り分け用

        _isAttacking = true;
        _hasHitThisSwing = false;
        _timeoutLeft = _attackTimeout;

        // ここから先の進行はクリップが持つ。終わりは OnAttackEnd が知らせてくる。
        _view?.PlayAttack();
    }

    /// <summary>
    /// 攻撃モーションの「当たるフレーム」で呼ばれる（Attack.anim の Animation Event）。
    /// ★Animation Event が呼べるように public・引数なしのまま維持する。
    /// </summary>
    public void OnAttackHitFrame()
    {
        Debug.Log("攻撃します");
        if (!_isAttacking || _hasHitThisSwing || _data == null)
        {
            return;
        }

        _hasHitThisSwing = true;

        Collider[] hits = Physics.OverlapSphere(Center.position, _data.Range, _targetMask);

        for (int i = 0; i < hits.Length; i++)
        {
            // ★Collider は胴体（子）に付き、IDamageable は PlayerRig のルートに付く（#41）。
            //   だから GetComponent ではなく GetComponentInParent。
            IDamageable target = hits[i].GetComponentInParent<IDamageable>();
            if (target == null)
            {
                continue;
            }

            Vector3 point = hits[i].ClosestPoint(Center.position);
            Vector3 normal = (Center.position - point).normalized;
            target.TakeDamage(
                new DamageInfo(_data.AttackPoint, point, normal, DamageType.EnemyMelee)
            );

            // ★1回の振りで2回入れない。同じリグの Collider を複数拾うことがあるので、
            //   最初に見つかった相手に入れたら抜ける（M1 の対象はプレイヤー1体だけ）。
            return;
        }
    }

    /// <summary>
    /// 攻撃モーションの終わり際で呼ばれる（Attack.anim の Animation Event）。
    /// ここがクールダウンの起点。★保険タイマーからも呼ばれるので、二重に来ても平気にしておく。
    /// </summary>
    public void OnAttackEnd()
    {
        if (!_isAttacking)
        {
            return;
        }

        _isAttacking = false;
        _elapsedTime = 0f;
    }

    /// <summary>
    /// 死亡などで攻撃を打ち切る（EnemyBrain が Dead に入ったときに呼ぶ）。
    /// ★_isAttacking を落とすので、このあと届く OnAttackHitFrame は1行目で空振りになる。
    /// </summary>
    public void CancelAttack()
    {
        _isAttacking = false;
    }

    private void OnEnable()
    {
        if (_view != null)
        {
            _view.Flinched += HandleFlinched;
        }
    }

    private void OnDisable()
    {
        if (_view != null)
        {
            _view.Flinched -= HandleFlinched;
        }
    }

    /// <summary>
    /// 攻撃中にのけぞった。予兆・攻撃のクリップが途中で切れて OnAttackEnd が来ないので、ここで打ち切る。
    /// ★当たる前に切れたならダメージは入らない（このあと届く OnAttackHitFrame は空振りになる）。
    /// ★クールダウンは打ち切った時点から数え直す。すぐ次の攻撃に入らないように。
    /// </summary>
    private void HandleFlinched()
    {
        if (!_isAttacking)
        {
            return;
        }

        _isAttacking = false;
        _elapsedTime = 0f;
    }

    private void Update()
    {
        _elapsedTime += Time.deltaTime;
        if (!_isAttacking)
        {
            return;
        }

        _timeoutLeft -= Time.deltaTime;
        if (_timeoutLeft <= 0f)
        {
            Debug.LogWarning(
                "[EnemyAttack] OnAttackEnd が来ませんでした。強制終了します。"
                    + "Attack.anim の Animation Event（関数名）と、遷移が途中で中断されていないかを確認してください。",
                this
            );
            OnAttackEnd();
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (_data == null)
        {
            return;
        }

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(Center.position, _data.Range);
    }
}
