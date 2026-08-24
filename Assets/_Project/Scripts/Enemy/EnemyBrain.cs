using UnityEngine;

/// <summary>
/// 敵の状態機械（#36 は器だけ）。遷移の中身は追跡 #44 と攻撃 #45 で入れる。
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
    private EnemyState _state;

    public EnemyState State => _state;
}
