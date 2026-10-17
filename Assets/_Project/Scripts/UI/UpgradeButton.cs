using UnityEngine;

/// <summary>
/// 強化選択のカード1枚（#50）。<b>Ray がどこから来たかは知らない</b>。
/// 指されたら絵が変わり、選ばれたらパネルに伝えるだけ。
///
/// ★XR Interaction Toolkit / EventSystem は使わない。「厚めの板 ＋ Collider」で受ける。
///   Collider は UI レイヤーに置き、VrPointer（#42）が GetComponentInParent で拾う。
///
/// ★UI は強化の効果を一切知らない。UpgradeData の絵を出すだけ（§3.3）。
///
/// ★カードの表面は、名前・説明まで描き込んだ1枚絵（UpgradeData.image）。
///   指されている間は UpgradeData.onHoverImage に差し替える。文字はコードで出さない。
/// </summary>
public sealed class UpgradeButton : MonoBehaviour, IPointerTarget
{
    [Header("同じ Prefab 内なのでドラッグでよい")]
    [SerializeField]
    private UpgradeSelectPanel _panel;

    [Header("カードの表面（厚めの板の前面に重ねて置く）")]
    [SerializeField]
    private SpriteRenderer _faceRenderer;

    [Header("「何も選ばない」ボタンのときの絵。現状 decision 差分は無い")]
    [SerializeField]
    private Sprite _skipSprite;

    /// <summary>
    /// 「何も選ばない」用のボタンか。★3枚のカードと<b>見た目を明確に分ける</b>こと。
    /// 3択のうちの1つに見えると誤爆する。スキップも選択回数を1つ消費する（#48）。
    /// </summary>
    [Header("「何も選ばない」ボタンとして使う")]
    [SerializeField]
    private bool _isSkip;

    private UpgradeData _data;
    private bool _highlighted;

    /// <summary>絵が未設定の強化を、強化ごとに1回だけ知らせるため。</summary>
    private UpgradeData _warnedMissingImage;

    public bool IsSkip => _isSkip;

    private void Awake()
    {
        RefreshFace();
    }

    /// <summary>抽選結果を1件受け取って描く。パネルが開くたびに呼ばれる。</summary>
    public void Bind(UpgradeData data)
    {
        _data = data;
        _highlighted = false;
        RefreshFace();
    }

    public void OnPointerEnter()
    {
        _highlighted = true;
        RefreshFace();
    }

    public void OnPointerExit()
    {
        _highlighted = false;
        RefreshFace();
    }

    /// <summary>
    /// ★パネルを閉じる前に呼ぶ。
    ///   ポインタ側は消えた対象に OnPointerExit() を呼べないので、
    ///   光ったまま非アクティブになり、次に開いたとき光ったままになる。
    /// </summary>
    public void ResetHighlight()
    {
        _highlighted = false;
        RefreshFace();
    }

    [ContextMenu("テスト：このボタンを選ぶ")]
    public void OnPointerSelect()
    {
        if (_panel == null)
        {
            return;
        }

        if (_isSkip)
        {
            _panel.Skip();
            return;
        }

        _panel.Select(_data);
    }

    /// <summary>
    /// 今の状態（どの強化か・指されているか）に合う絵に差し替える。
    /// ★スキップには decision 差分が無いので常に _skipSprite のまま。
    /// </summary>
    private void RefreshFace()
    {
        if (_faceRenderer == null)
        {
            return;
        }

        if (_isSkip)
        {
            if (_skipSprite != null)
            {
                _faceRenderer.sprite = _skipSprite;
            }

            return;
        }

        if (_data == null)
        {
            return;
        }

        // 指されている絵が無い強化は、通常の絵のまま（指しても変わらないだけで、表示は崩さない）。
        Sprite sprite =
            _highlighted && _data.onHoverImage != null ? _data.onHoverImage : _data.image;

        if (sprite == null && _warnedMissingImage != _data)
        {
            _warnedMissingImage = _data;
            Debug.LogWarning(
                $"[UpgradeButton] {_data.name} の image が未設定です。カードが空白になります。",
                _data
            );
        }

        // ★null でも差し替える。前に出ていた別の強化の絵が残ると、違うカードに見えてしまう。
        _faceRenderer.sprite = sprite;
    }
}
