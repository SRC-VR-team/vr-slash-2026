using UnityEngine;

/// <summary>
/// 【デバッグ専用・使い捨て】GunWeapon(#38) の当たり確認用の的。
/// Cube などに付け、レイヤーを Damageable にして使う。
/// TakeDamage が呼ばれたら Console にログを出すだけ。M1 の製品コードではない。
/// </summary>
public sealed class DebugDamageTarget : MonoBehaviour, IDamageable/* TODO(1): 実装すべき「契約」を1つ足す */
{
    // TODO(2): この的を「敵扱い(コンボに数える)」にするか、Inspector で切り替えたい。
    //          切り替え用のフィールドを1つ用意する（既定は敵＝true でよい）。
    //          ・Inspector に出すには、private なら何の属性が要るか？
    [SerializeField] private bool _isConsiderEnemy = true;
    // ── ここから下は「契約(IDamageable)」を満たすために必要なメンバー ──
    // TODO(3): ダメージを受けたときに呼ばれるメソッドを実装する。
    //          ・シグネチャ（戻り値・引数の型・引数の渡し方の修飾子）は契約と“完全に一致”させること。
    //            一致していないと「実装したつもり」でコンパイルエラーになる。
    //          ・中身は Debug.Log で「いくら・どこに」当たったかを出す（info の中身を使う）。
    //            自分自身の名前も出すと、複数の的を並べたとき見分けやすい。

    public void TakeDamage(in DamageInfo info)
    {
        Debug.Log($"This Enemy is {gameObject.name}!  Damage is {info.Amount},  Hit on {info.Point} Player hit it by {info.Type}");
    }

    // TODO(4): 「コンボに数えるか」を返すプロパティを実装する。
    //          ・TODO(2) のフィールドの値をそのまま返すだけ。
    public bool BuildsCombo
    {
        get
        {
            return _isConsiderEnemy;
        }
    }

    
}
