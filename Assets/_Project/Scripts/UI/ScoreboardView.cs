using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// スコアボード（#193）の表示側。保存された全プレイを、スコアの高い順に並べて行として描く。
/// 並べ替えと描画だけを持つ。保存形式は RunRecordStore が決め、ここは読むだけ。
/// </summary>
public sealed class ScoreboardView : MonoBehaviour
{
    [Header("全モジュールの一覧（強化選択と同じカタログ）")]
    [SerializeField]
    private UpgradeCatalog _catalog;

    [Header("1行の見本（非アクティブにしておく）")]
    [SerializeField]
    private ScoreboardRow _rowTemplate;

    [Header("行を並べる親")]
    [SerializeField]
    private Transform _rowRoot;

    private readonly List<ScoreboardRow> _rows = new List<ScoreboardRow>();

    private void OnEnable()
    {
        Refresh();
    }

    public void Refresh()
    {
        foreach (ScoreboardRow row in _rows)
        {
            if (row != null)
            {
                Destroy(row.gameObject);
            }
        }

        _rows.Clear();

        if (_rowTemplate == null || _rowRoot == null)
        {
            return;
        }

        List<RunRecord> sorted = RunRecordStore
            .ReadAll()
            .OrderByDescending(record => record.score)
            .ToList();

        for (int i = 0; i < sorted.Count; i++)
        {
            ScoreboardRow row = Instantiate(_rowTemplate, _rowRoot);
            row.gameObject.SetActive(true);
            row.Bind(i + 1, sorted[i], _catalog);
            _rows.Add(row);
        }
    }
}
