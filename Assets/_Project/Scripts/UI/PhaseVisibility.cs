using UnityEngine;

/// <summary>
/// 指定したフェーズの間だけ、対象を隠す。
///
/// 用途：パススルー中に HP / スコア / 脅威リングの HUD を消す（設計ガイド §5.5 の表）。
/// 現実世界が見えている間に HUD が浮いたままだと、体験として明確に壊れる。
/// しかも HUD は頭に固定してあるので、どこを向いても視界の同じ位置に残ってしまう。
///
/// ★表示するものごとにフェーズ購読を書くと、同じコードが #52 #53 #98 に3つ並ぶ。
///   「隠す」だけを担当する小さな部品にして、HUD のルートに1つ付ける。
/// </summary>
public sealed class PhaseVisibility : MonoBehaviour
{
    [Header("隠す対象。★このスクリプトが載る物とは別にすること")]
    [SerializeField]
    private GameObject _target;

    [Header("このフェーズの間は隠す")]
    [SerializeField]
    private GamePhase[] _hideIn = { GamePhase.Passthrough };

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        Refresh();
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>
    /// ★シーン開始時はここが本番。イベントは「変化」しか伝えないので、
    /// Play 開始直後の状態はここで引く（#52 で踏んだのと同じ罠）。
    /// </summary>
    private void Start()
    {
        Refresh();
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (_target == null)
        {
            return;
        }

        // ★自分自身を対象にすると、隠した瞬間に OnDisable で購読が外れ、
        //   フェーズが戻っても二度と表示されなくなる。構造的に防ぐ。
        if (_target == gameObject)
        {
            Debug.LogError(
                "[PhaseVisibility] 対象に自分自身を指定できません。子オブジェクトを指定してください。",
                this
            );
            return;
        }

        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return; // Sandbox で GameSystem が無くても落ちない（表示したままにする）
        }

        _target.SetActive(!ShouldHide(gm.Phase));
    }

    private bool ShouldHide(GamePhase phase)
    {
        if (_hideIn == null)
        {
            return false;
        }

        foreach (GamePhase p in _hideIn)
        {
            if (p == phase)
            {
                return true;
            }
        }

        return false;
    }
}
