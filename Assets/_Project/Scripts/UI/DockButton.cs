using TMPro;
using UnityEngine;

/// <summary>
/// Dock の操作パネルのボタン1枚（#54）。構造は #50 の UpgradeButton と同じで、
/// <b>厚めの板 ＋ Collider ＋ IPointerTarget</b>。EventSystem は使わない。
///
/// ★Collider は UI レイヤーに置く。VrPointer（#42）が GetComponentInParent で拾う。
/// </summary>
public sealed class DockButton : MonoBehaviour, IPointerTarget
{
    public enum DockAction
    {
        StartGame,
        Config,
    }

    [Header("同じ Prefab 内なのでドラッグでよい")]
    [SerializeField]
    private DockPanel _panel;

    [SerializeField]
    private DockAction _action = DockAction.StartGame;

    [SerializeField]
    private TMP_Text _text;

    [Header("テキストの色（通常 / 指されている）")]
    [SerializeField]
    private Color _normalColor = new Color(0.22f, 0.25f, 0.32f);

    [SerializeField]
    private Color _highlightColor = new Color(0.4f, 0.85f, 1f);

    [Header("カードの表面（厚めの板の前面に重ねて置く）")]
    [SerializeField]
    private SpriteRenderer _faceRenderer;

    [Header("表面の絵（通常 / 指されている）")]
    [SerializeField]
    private Sprite _faceNormalSprite;

    [SerializeField]
    private Sprite _faceHighlightSprite;

    private void Awake()
    {
        ApplyColor(_normalColor);
        ApplyFace(_faceNormalSprite);
    }

    public void OnPointerEnter()
    {
        ApplyColor(_highlightColor);
        ApplyFace(_faceHighlightSprite);
    }

    public void OnPointerExit()
    {
        ApplyColor(_normalColor);
        ApplyFace(_faceNormalSprite);
    }

    /// <summary>★パネルを閉じる前に呼ぶ。消えた対象に OnPointerExit は届かない。</summary>
    public void ResetHighlight()
    {
        ApplyColor(_normalColor);
        ApplyFace(_faceNormalSprite);
    }

    [ContextMenu("テスト：このボタンを押す")]
    public void OnPointerSelect()
    {
        if (_panel == null)
        {
            return;
        }

        switch (_action)
        {
            case DockAction.StartGame:
                _panel.StartGame();
                break;

            case DockAction.Config:
                _panel.OpenConfig();
                break;
        }
    }

    private void ApplyColor(Color color)
    {
        if (_text == null)
        {
            return;
        }

        _text.color = color;
    }

    private void ApplyFace(Sprite sprite)
    {
        if (_faceRenderer == null || sprite == null)
        {
            return;
        }

        _faceRenderer.sprite = sprite;
    }
}
