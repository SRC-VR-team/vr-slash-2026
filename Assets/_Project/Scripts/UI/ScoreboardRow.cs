using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// スコアボードの1行（#193）。1回のプレイの結果を描く。
/// 全モジュールのアイコンを並べ、その回で適用したものは明るく、未適用のものは暗くする。
/// ★アイコンの見本（_iconTemplate）は非アクティブの子として置き、そこから複製する。
/// </summary>
public sealed class ScoreboardRow : MonoBehaviour
{
    [SerializeField]
    private TMP_Text _rank;

    [SerializeField]
    private TMP_Text _score;

    [SerializeField]
    private TMP_Text _kills;

    [Header("アイコンの見本（非アクティブの子）。全モジュール分を複製する")]
    [SerializeField]
    private SpriteRenderer _iconTemplate;

    [SerializeField]
    private float _iconSpacing = 0.1f;

    [Header("適用した / していない の色")]
    [SerializeField]
    private Color _appliedColor = Color.white;

    [SerializeField]
    private Color _unappliedColor = new Color(0.25f, 0.25f, 0.28f, 1f);

    public void Bind(int rank, RunRecord record, UpgradeCatalog catalog)
    {
        _rank.text = $"{rank}位";
        _score.text = record.score.ToString("N0");
        _kills.text = $"撃破 {record.kills}";

        var applied = new HashSet<string>(record.modules ?? Array.Empty<string>());
        UpgradeData[] all = catalog != null ? catalog.all : Array.Empty<UpgradeData>();

        for (int i = 0; i < all.Length; i++)
        {
            UpgradeData module = all[i];
            if (module == null)
            {
                continue;
            }

            SpriteRenderer icon = Instantiate(_iconTemplate, transform);
            icon.gameObject.SetActive(true);
            icon.transform.localPosition = new Vector3(i * _iconSpacing, 0f, 0f);
            icon.sprite = module.icon;
            icon.color = applied.Contains(module.displayName) ? _appliedColor : _unappliedColor;
        }
    }
}
