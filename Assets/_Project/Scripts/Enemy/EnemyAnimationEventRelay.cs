using UnityEngine;

/// <summary>
/// モデル側の Animator が出す Animation Event を、親の EnemyAttack へ中継する。
/// ★Animator と同じ GameObject（FBX のルート）に付ける。
///
/// Animation Event は「Animator と同じ GameObject のスクリプト」にしか届かない。
/// 一方、アニメーションは FBX のルートから見た骨の場所で記録されているので、Animator は
/// FBX 側に置く必要がある。敵本体（EnemyAttack など）は親のルートに置いたまま、
/// イベントだけをここで渡すことで、モデルを差し替えても本体の構造を変えずに済む。
///
/// ★メソッド名はクリップのイベントの Function 名と完全に一致させる（引数なし）。
/// </summary>
public sealed class EnemyAnimationEventRelay : MonoBehaviour
{
    [Tooltip("中継先。未設定なら親から探す")]
    [SerializeField]
    private EnemyAttack _attack;

    private void Awake()
    {
        if (_attack == null)
        {
            _attack = GetComponentInParent<EnemyAttack>();
        }

        if (_attack == null)
        {
            Debug.LogWarning(
                "[EnemyAnimationEventRelay] 親に EnemyAttack が見つかりません。",
                this
            );
        }
    }

    /// <summary>攻撃が当たるフレーム（Attack クリップのイベント）。</summary>
    public void OnAttackHitFrame()
    {
        if (_attack != null)
        {
            _attack.OnAttackHitFrame();
        }
    }

    /// <summary>攻撃の終わり際（Attack クリップのイベント）。</summary>
    public void OnAttackEnd()
    {
        if (_attack != null)
        {
            _attack.OnAttackEnd();
        }
    }
}
