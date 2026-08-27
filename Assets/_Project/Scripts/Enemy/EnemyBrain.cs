using UnityEngine;

/// <summary>
/// 敵の状態機械（#44）。<b>「今どうすべきか」を決める</b>だけで、動かすのは EnemyMotor。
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

    private EnemyState _state = EnemyState.Idle;

    public EnemyState State => _state;

    private void Start()
    {
        // Motor 側の初期状態と食い違わないよう、開始時に1回そろえる。
        _motor?.SetState(_state);
    }

    private void Update()
    {
        // ★プレイヤーが居なければ Idle のまま（Sandbox で敵だけ置いても落ちない・#44 の DoD）。
        //   攻撃状態への遷移は #45 で足す。
        SetState(PlayerRegistry.Player != null ? EnemyState.Chase : EnemyState.Idle);
    }

    /// <summary>
    /// 状態を書き換える<b>唯一の場所</b>。変わったときだけ Motor に伝えるので、
    /// 「状態は変わったのに Motor が知らない」が構造的に起こらない。
    /// </summary>
    private void SetState(EnemyState next)
    {
        if (_state == next)
        {
            return;
        }
        Debug.Log($"{next}の状態です。");
        _state = next;
        _motor?.SetState(_state);
    }
}
