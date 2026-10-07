using UnityEngine;

/// <summary>
/// 敵の状態機械（#44 / #45）。<b>「今どうすべきか」を決める</b>だけで、
/// 動かすのは EnemyMotor、攻撃の手順は EnemyAttack、見た目は EnemyView。
/// 状態を書き換える口はこのクラスに閉じる（外からは読み取りのみ）。
/// </summary>
public sealed class EnemyBrain : MonoBehaviour
{
    public enum EnemyState
    {
        Idle,
        Chase,
        Attack,
        Dead,
    }

    [SerializeField]
    private EnemyMotor _motor;

    [SerializeField]
    private EnemyAttack _attack;

    [SerializeField]
    private EnemyView _view;

    private EnemyState _state = EnemyState.Idle;

    public EnemyState State => _state;

    private void Start()
    {
        // 各所の初期状態と食い違わないよう、開始時に1回そろえる。
        _motor?.SetState(_state);
        _view?.SetState(_state);
    }

    private void Update()
    {
        // ★Dead は終端。プレイヤー不在の Idle より先に見ないと、死体が Idle に戻る。
        if (_state == EnemyState.Dead)
        {
            return;
        }

        // ★プレイヤーが居なければ Idle（Sandbox で敵だけ置いても落ちない・#44 の DoD）。
        if (PlayerRegistry.Player == null)
        {
            SetState(EnemyState.Idle);
            return;
        }

        // ★予兆を出した以上は振り切らせる。攻撃が終わるまで Attack を維持し、
        //   終わったら Chase に戻す（クールダウン中は追いかけ直す）。
        if (_state == EnemyState.Attack)
        {
            if (_attack != null && _attack.IsAttacking)
            {
                return;
            }

            SetState(EnemyState.Chase);
            return;
        }

        // 入る条件は CanAttack（射程・クールダウン）。IsAttacking は「もう始まっているか」
        // であって入る条件ではない。
        if (_attack != null && _attack.CanAttack)
        {
            SetState(EnemyState.Attack);
            return;
        }

        SetState(EnemyState.Chase);
    }

    /// <summary>
    /// EnemyHealth が死亡を知らせる口。状態を決めるのは引き続きこのクラス。
    /// </summary>
    public void NotifyDead()
    {
        SetState(EnemyState.Dead);
    }

    /// <summary>
    /// 状態を書き換える<b>唯一の場所</b>。変わったときだけ伝えるので、
    /// 「状態は変わったのに Motor が知らない」が構造的に起こらない。
    /// </summary>
    private void SetState(EnemyState next)
    {
        if (_state == next)
        {
            return;
        }

        Debug.Log($"[Brain] {_state} → {next}", this); // 切り分け用。済んだら消す
        _state = next;
        _motor?.SetState(_state);
        _view?.SetState(_state);

        // ★攻撃の開始は「変わった瞬間」に1回だけ。Update から毎フレーム呼ばない。
        if (_state == EnemyState.Attack)
        {
            _attack?.BeginAttack();
        }

        // ★死んだら振りかけの攻撃を打ち切る。止めないと死体のクリップが当たり判定を出す。
        if (_state == EnemyState.Dead)
        {
            _attack?.CancelAttack();
        }
    }
}
