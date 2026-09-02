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

    [Header("ハイライトする枠")]
    [SerializeField]
    private Renderer _frame;

    [Header("色（通常 / 指されている）")]
    [SerializeField]
    private Color _normalColor = new Color(0.22f, 0.25f, 0.32f);

    [SerializeField]
    private Color _highlightColor = new Color(0.4f, 0.85f, 1f);

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color"); // Built-in

    private MaterialPropertyBlock _block;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();
        ApplyColor(_normalColor);
    }

    public void OnPointerEnter()
    {
        ApplyColor(_highlightColor);
    }

    public void OnPointerExit()
    {
        ApplyColor(_normalColor);
    }

    /// <summary>★パネルを閉じる前に呼ぶ。消えた対象に OnPointerExit は届かない。</summary>
    public void ResetHighlight()
    {
        ApplyColor(_normalColor);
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
