using UnityEngine;

/// <summary>
/// プレイヤーの被弾口（#41）。敵の攻撃（#45）も破壊可能障害物との衝突（#59）も、
/// 「相手が誰か」を知らないまま IDamageable.TakeDamage を呼んでくる。
/// このクラスはそれを受けて GameManager への報告に変換するだけ。
///
/// ★HP の実体は HpSystem のみが持つ。ここに HP 変数を作らない（二重管理はバグの温床）。
/// ★無敵時間（0.5秒）の判断も HpSystem 側。ここでは持たない。
/// </summary>
public sealed class PlayerHitbox : MonoBehaviour, IDamageable   // TODO(A): 実装すべきインターフェースが1つ足りない
{
    public void TakeDamage(in DamageInfo info)
    {
        GameManager.Instance?.ReportPlayerDamaged(info.Amount);
        Debug.Log($"Player take {info.Amount} Damage {info.Type}!");
    }

    public bool BuildsCombo
    {
        get
        {
            return false;
        }
    }
}

// ─────────────────────────────────────────────────────────────
// TODO(E): Unity 側の作業（コードではなくシーン / Prefab の話）
//
//   1. このコンポーネントと Collider をどこに置くか。
//      ・設計ガイドの落とし穴：「Hitbox は頭ではなく胴体の想定位置に置く。
//        頭に判定を置くと屈んだだけで当たらなくなる」
//      ・PlayerRig のルートは「喫水線」がピボット。そこに Collider を置くと高さが合わない。
//      ・#45（敵の攻撃）は OverlapSphere で Player レイヤーの Collider を拾い、
//        GetComponentInParent<IDamageable>() で相手を取る。
//        → この事実から「スクリプトを付ける場所」と「Collider を付ける場所」は
//          同じでなければならないか？ 違ってよいか？
//
//   2. Layer は Player にする（敵の OverlapSphere が Player Layer を見る）。
//      ★レイヤーの追加が必要なら ProjectSettings の単独コミットにする（他の変更と混ぜない）。
//
//   3. Collider は isTrigger にすべきか？ 船は ShipMover が transform を直接動かしている。
//      → #40 で分かったこと：トリガー判定には Rigidbody（Is Kinematic）が要る。
//        PlayerRig のルートに1つ付いていれば、子の Collider はまとめて面倒を見てもらえる。
//
// TODO(F): Sandbox でのテスト（DoD：「デバッグから TakeDamage を呼ぶと ReportPlayerDamaged が呼ばれる」）
//
//   ・_Sandbox/MajicalYumeko/ に「キーを押したら TakeDamage を呼ぶ」だけの小さな
//     デバッグ用スクリプトを置く（既存の DebugDamageTarget.cs が参考になる）。
//   ・★GameSystem.prefab をシーンに置くこと。
//     GameManager を空の GameObject に AddComponent しただけだと _hpSystem が null で、
//     ReportPlayerDamaged が「エラーも警告も出さずに」何もしない。
//   ・確認するのは HpSystem.OnHpChanged が飛ぶこと。
//     無敵時間が 0.5 秒あるので、連打しても減るのは 0.5 秒に1回だけになるはず（これも確認材料）。
// ─────────────────────────────────────────────────────────────
