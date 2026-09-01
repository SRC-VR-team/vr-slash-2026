using TMPro;
using UnityEngine;

/// <summary>
/// 強化選択のカード1枚（#50）。<b>Ray がどこから来たかは知らない</b>。
/// 指されたら光り、選ばれたらパネルに伝えるだけ。
///
/// ★XR Interaction Toolkit / EventSystem は使わない。「厚めの板 ＋ Collider」で受ける。
///   Collider は UI レイヤーに置き、VrPointer（#42）が GetComponentInParent で拾う。
///
/// ★UI は強化の効果を一切知らない。displayName と description を出すだけ（§3.3）。
/// </summary>
public sealed class UpgradeButton : MonoBehaviour, IPointerTarget
{
    [Header("同じ Prefab 内なのでドラッグでよい")]
    [SerializeField]
    private UpgradeSelectPanel _panel;

    [Header("ハイライトする枠")]
    [SerializeField]
    private Renderer _frame;

    [SerializeField]
    private TMP_Text _nameText;

    [SerializeField]
    private TMP_Text _descText;

    [Header("色（通常 / 指されている）")]
    [SerializeField]
    private Color _normalColor = new Color(0.22f, 0.25f, 0.32f);

    [SerializeField]
    private Color _highlightColor = new Color(0.95f, 0.8f, 0.35f);

    /// <summary>
    /// 「何も選ばない」用のボタンか。★3枚のカードと<b>見た目を明確に分ける</b>こと。
    /// 3択のうちの1つに見えると誤爆する。スキップも選択回数を1つ消費する（#48）。
    /// </summary>
    [Header("「何も選ばない」ボタンとして使う")]
    [SerializeField]
    private bool _isSkip;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color"); // Built-in

    private MaterialPropertyBlock _block;

    private UpgradeData _data;

    public bool IsSkip => _isSkip;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();
        ApplyColor(_normalColor);
    }

    /// <summary>抽選結果を1件受け取って描く。パネルが開くたびに呼ばれる。</summary>
    public void Bind(UpgradeData data)
    {
        _data = data;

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
        ApplyColor(_highlightColor);
    }

    public void OnPointerExit()
    {
        ApplyColor(_normalColor);
    }

    /// <summary>
    /// ★パネルを閉じる前に呼ぶ。
    ///   ポインタ側は消えた対象に OnPointerExit() を呼べないので、
    ///   光ったまま非アクティブになり、次に開いたとき光ったままになる。
    /// </summary>
    public void ResetHighlight()
    {
        ApplyColor(_normalColor);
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
    /// ★material を直接触るとマテリアルが複製されて増える。
    ///   MaterialPropertyBlock なら複製されない（HpBarUI / EnemyView と同じ理由）。
    /// </summary>
    private void ApplyColor(Color color)
    {
        if (_frame == null)
        {
            return;
        }

        if (_block == null)
        {
            _block = new MaterialPropertyBlock();
        }

        _frame.GetPropertyBlock(_block);
        _block.SetColor(BaseColorId, color);
        _block.SetColor(ColorId, color);
        _frame.SetPropertyBlock(_block);
    }
}
