using TMPro;
using UnityEngine;

/// <summary>
/// スコアボードの1行（#193）。順位・スコア・キル数と、全モジュールのアイコンの格子。
/// 適用したモジュールは色付きのアイコン（UpgradeData.iconSelected）、
/// 未適用は白黒のアイコン（UpgradeData.icon）を少し暗くして出す（白丸・黒丸の代わり）。
/// ★アイコンの見本（_iconTemplate）は非アクティブの子として置き、そこから複製する。
/// ★1位だけ字を大きくする（isTop）。行の高さの差は ScoreboardView が決める。
/// </summary>
public sealed class ScoreboardRow : MonoBehaviour
{
    [SerializeField]
    private TMP_Text _score;

    [SerializeField]
    private TMP_Text _kills;

    [Header("字の大きさ（通常 / 1位）")]
    [SerializeField]
    private float _scoreFontSize = 40f;

    [SerializeField]
    private float _topScoreFontSize = 72f;

    [SerializeField]
    private float _rankFontSize = 40f;

    [SerializeField]
    private float _topRankFontSize = 72f;

    [Header("アイコンの見本（非アクティブの子）。全モジュール分を複製する")]
    [SerializeField]
    private SpriteRenderer _iconTemplate;

    [Tooltip("1行に並べるアイコンの数。モジュールが増えると下の段へ回る")]
    [SerializeField]
    private int _columns = 5;

    [SerializeField]
    private Vector2 _iconSpacing = new Vector2(0.12f, 0.12f);

    [Header("適用した / していない のアイコンに掛ける色")]
    [SerializeField]
    private Color _appliedColor = Color.white;

    [Tooltip("白黒のアイコンを少し暗くする。暗くしすぎると黒い背景に沈んで見えなくなる")]
    [SerializeField]
    private Color _unappliedColor = new Color(0.65f, 0.65f, 0.65f, 1f);

    public void Bind(int rank, RunRecord record, UpgradeCatalog catalog, bool isTop)
    {
        _score.text = record.score.ToString("N0");
        _score.fontSize = isTop ? _topScoreFontSize : _scoreFontSize;

        _kills.text = record.kills.ToString();

        BindModules(record, catalog);
    }

    /// <summary>並べ方はリザルトの各ステージのカードと共通（ModuleIconGrid）。</summary>
    private void BindModules(RunRecord record, UpgradeCatalog catalog)
    {
        ModuleIconGrid.Build(
            _iconTemplate,
            transform,
            _iconTemplate.transform.localPosition,
            catalog,
            record.modules,
            _columns,
            _iconSpacing,
            _appliedColor,
            _unappliedColor
        );
    }
}
