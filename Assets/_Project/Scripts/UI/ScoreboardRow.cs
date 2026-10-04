using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// スコアボードの1行（#193）。順位・スコア・キル数と、全モジュールのアイコンの格子。
/// 適用したモジュールは明るく、未適用は暗くする（白丸・黒丸の代わりにアイコンを使う）。
/// ★アイコンの見本（_iconTemplate）は非アクティブの子として置き、そこから複製する。
/// ★1位だけ字を大きくする（isTop）。行の高さの差は ScoreboardView が決める。
/// </summary>
public sealed class ScoreboardRow : MonoBehaviour
{
    [SerializeField]
    private TMP_Text _rank;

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

    [Header("適用した / していない の色")]
    [SerializeField]
    private Color _appliedColor = Color.white;

    [SerializeField]
    private Color _unappliedColor = new Color(0.25f, 0.25f, 0.28f, 1f);

    public void Bind(int rank, RunRecord record, UpgradeCatalog catalog, bool isTop)
    {
        _rank.text = rank.ToString();
        _rank.fontSize = isTop ? _topRankFontSize : _rankFontSize;

        _score.text = record.score.ToString("N0");
        _score.fontSize = isTop ? _topScoreFontSize : _scoreFontSize;

        _kills.text = record.kills.ToString();

        BindModules(record, catalog);
    }

    private void BindModules(RunRecord record, UpgradeCatalog catalog)
    {
        var applied = new HashSet<string>(record.modules ?? Array.Empty<string>());
        UpgradeData[] all = catalog != null ? catalog.all : Array.Empty<UpgradeData>();
        int columns = Mathf.Max(1, _columns);

        Vector3 origin = _iconTemplate.transform.localPosition;

        int slot = 0;
        for (int i = 0; i < all.Length; i++)
        {
            UpgradeData module = all[i];
            if (module == null)
            {
                continue;
            }

            SpriteRenderer icon = Instantiate(_iconTemplate, transform);
            icon.gameObject.SetActive(true);

            int column = slot % columns;
            int row = slot / columns;
            icon.transform.localPosition =
                origin + new Vector3(column * _iconSpacing.x, -row * _iconSpacing.y, 0f);

            icon.sprite = module.icon;
            icon.color = applied.Contains(module.displayName) ? _appliedColor : _unappliedColor;
            slot++;
        }
    }
}
