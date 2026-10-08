using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// スコアボード（#193）の表示側。保存された全プレイを、スコアの高い順に上から並べる。
/// 1位だけ行を高くして、区切り線の上に大きく出す。
/// 並べ替えと配置だけを持つ。保存形式は RunRecordStore が決め、ここは読むだけ。
/// </summary>
public sealed class ScoreboardView : MonoBehaviour
{
    [Header("全モジュールの一覧（強化選択と同じカタログ）")]
    [SerializeField]
    private UpgradeCatalog _catalog;

    [Header("1行の見本（非アクティブにしておく）")]
    [SerializeField]
    private ScoreboardRow _rowTemplate;

    [Header("行を並べる親。ここを原点として下へ並べる")]
    [SerializeField]
    private Transform _rowRoot;

    [Header("行の高さ（m）。1位だけ高くして区切り線の上に大きく出す")]
    [SerializeField]
    private float _topRowHeight = 0.75f;

    [SerializeField]
    private float _rowHeight = 0.45f;

    [Header("表示する上位件数")]
    [SerializeField]
    private int _maxRows = 5;

    private readonly List<ScoreboardRow> _rows = new List<ScoreboardRow>();

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        Refresh();
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>Title に戻るたびに読み直す。起動直後は記録が無いので、ここで初めて中身が出る。</summary>
    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.Title)
        {
            Refresh();
        }
    }

    /// <summary>
    /// 位置は Dock 付近の StageAnchor（Scoreboard）から取る。世界に固定し、船や頭には付けない。
    /// 取れなければシーンに置いたままの位置に留まる（Sandbox 対応）。
    /// </summary>
    private void LateUpdate()
    {
        if (StageAnchorRegistry.TryGet(StageAnchorId.Scoreboard, 0, out Pose pose))
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
        }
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
            .Take(_maxRows)
            .ToList();

        float y = 0f;
        for (int i = 0; i < sorted.Count; i++)
        {
            bool isTop = i == 0;
            ScoreboardRow row = Instantiate(_rowTemplate, _rowRoot);
            row.gameObject.SetActive(true);
            row.transform.localPosition = new Vector3(0f, y, 0f);
            row.Bind(i + 1, sorted[i], _catalog, isTop);
            _rows.Add(row);

            y -= isTop ? _topRowHeight : _rowHeight;
        }
    }
}
