using TMPro;
using UnityEngine;

/// <summary>
/// 強化選択のカード1枚（#50）。<b>Ray がどこから来たかは知らない</b>。
/// 指されたら絵が変わり、選ばれたらパネルに伝えるだけ。
///
/// ★XR Interaction Toolkit / EventSystem は使わない。「厚めの板 ＋ Collider」で受ける。
///   Collider は UI レイヤーに置き、VrPointer（#42）が GetComponentInParent で拾う。
///
/// ★UI は強化の効果を一切知らない。displayName と description を出すだけ（§3.3）。
///
/// ★見た目は色ではなく絵の差し替えで表現する（zawa素材・kyouka_gamen）。
///   剣用の強化なら card_blade 系、銃用の強化なら card_gun 系を使い、
///   指されている間は card_{gun|blade}_decision に切り替える。
/// </summary>
public sealed class UpgradeButton : MonoBehaviour, IPointerTarget
{
    [Header("同じ Prefab 内なのでドラッグでよい")]
    [SerializeField]
    private UpgradeSelectPanel _panel;

    [Header("カードの表面（厚めの板の前面に重ねて置く）")]
    [SerializeField]
    private SpriteRenderer _faceRenderer;

    [Header("銃用強化のときの絵（通常 / 指されている）")]
    [SerializeField]
    private Sprite _gunNormalSprite;

    [SerializeField]
    private Sprite _gunDecisionSprite;

    [Header("剣用強化のときの絵（通常 / 指されている）")]
    [SerializeField]
    private Sprite _bladeNormalSprite;

    [SerializeField]
    private Sprite _bladeDecisionSprite;

    [Header("「何も選ばない」ボタンのときの絵。現状 decision 差分は無い")]
    [SerializeField]
    private Sprite _skipSprite;

    [SerializeField]
    private TMP_Text _nameText;

    [SerializeField]
    private TMP_Text _descText;

    [Header("テキストの色（通常 / 指されている）")]
    [SerializeField]
    private Color _normalTextColor = Color.white;

    [SerializeField]
    private Color _highlightedTextColor = Color.white;

    /// <summary>
    /// 「何も選ばない」用のボタンか。★3枚のカードと<b>見た目を明確に分ける</b>こと。
    /// 3択のうちの1つに見えると誤爆する。スキップも選択回数を1つ消費する（#48）。
    /// </summary>
    [Header("「何も選ばない」ボタンとして使う")]
    [SerializeField]
    private bool _isSkip;

    private UpgradeData _data;
    private bool _highlighted;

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

        if (_nameText != null)
        {
            _nameText.text = data != null ? data.displayName : string.Empty;
        }

        if (_descText != null)
        {
            _descText.text = data != null ? data.description : string.Empty;
        }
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
    /// 今の状態（銃/剣・指されているか）に合う絵に差し替える。
    /// ★スキップには decision 差分が無いので常に _skipSprite のまま。
    /// </summary>
    private void RefreshFace()
    {
        Color textColor = _highlighted ? _highlightedTextColor : _normalTextColor;

        if (_nameText != null)
        {
            _nameText.color = textColor;
        }

        if (_descText != null)
        {
            _descText.color = textColor;
        }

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

        bool isGun = _data.target == WeaponKind.Gun;
        Sprite sprite = _highlighted
            ? (isGun ? _gunDecisionSprite : _bladeDecisionSprite)
            : (isGun ? _gunNormalSprite : _bladeNormalSprite);

        if (sprite != null)
        {
            _faceRenderer.sprite = sprite;
        }
    }
}
