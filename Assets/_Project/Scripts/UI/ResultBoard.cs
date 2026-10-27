using TMPro;
using UnityEngine;

/// <summary>
/// リザルト画面の中身。Zawa さんの板（result_plane）の上に、ステージごとの撃破数・スクリーンショット・
/// 付けていたモジュールと、総合の撃破数・スコアを載せる。
/// モジュールの出し方はスコアボードの行と同じ（ModuleIconGrid を共用）。
///
/// ★<b>表示するだけ</b>。出し入れ・置き場所・開くタイミングは、親の PassthroughPanel が持つ。
///   「ゲームに戻る」ボタンと同じ板に載せて、一緒に開閉する（アンカーも CRT 演出も1つで済む）。
/// ★数字は Cleared に入った瞬間に取った記録（GameManager.LastRun）を、開くときに受け取る。
///   開くのは Passthrough に入ってからなので、その間に数字が動いても表示はずれない。
/// </summary>
public sealed class ResultBoard : MonoBehaviour
{
    [Header("ステージごとの撃破数（左のカードから順に）")]
    [SerializeField]
    private TMP_Text[] _stageKills;

    [Header("ステージごとのスクリーンショットを出す枠（左のカードから順に）")]
    [SerializeField]
    private SpriteRenderer[] _screenshotFrames;

    [Tooltip("左のカードから順に入れる。空の所は何も出さない")]
    [SerializeField]
    private Sprite[] _screenshots;

    [Tooltip(
        "スクリーンショットを収める大きさ（この板の中の長さ）。縦横比は保ったまま、この中に収める"
    )]
    [SerializeField]
    private Vector2 _screenshotSize = new Vector2(0.25f, 0.1f);

    [Header("ステージごとに付けていたモジュール（スコアボードの行と同じ出し方）")]
    [SerializeField]
    private UpgradeCatalog _catalog;

    [Tooltip("アイコンの見本（非アクティブの子）。全モジュール分を複製する")]
    [SerializeField]
    private SpriteRenderer _moduleIconTemplate;

    [Tooltip("アイコンを並べる親（左のカードから順に）。親の位置が左上のアイコンになる")]
    [SerializeField]
    private Transform[] _moduleGrids;

    [Tooltip("1行に並べるアイコンの数。モジュールが増えると下の段へ回る")]
    [SerializeField]
    private int _moduleColumns = 5;

    [SerializeField]
    private Vector2 _moduleIconSpacing = new Vector2(0.05f, 0.038f);

    [Header("適用した / していない のアイコンに掛ける色（スコアボードと同じ）")]
    [SerializeField]
    private Color _appliedColor = Color.white;

    [SerializeField]
    private Color _unappliedColor = new Color(0.3962264f, 0.3962264f, 0.3962264f, 1f);

    [Header("総合結果")]
    [SerializeField]
    private TMP_Text _totalKills;

    [SerializeField]
    private TMP_Text _totalScore;

    /// <summary>記録が無い（Sandbox や ContextMenu から開いた）ときは「-」を出す。</summary>
    public void Bind(RunRecord record)
    {
        StageRecord[] stages = record != null ? record.stages : null;
        for (int i = 0; i < _stageKills.Length; i++)
        {
            if (_stageKills[i] == null)
            {
                continue;
            }

            StageRecord stage = StageAt(stages, i);
            _stageKills[i].text = stage != null ? stage.kills.ToString() : "-";
        }

        BindModules(stages);

        if (_totalKills != null)
        {
            _totalKills.text = record != null ? record.kills.ToString() : "-";
        }

        if (_totalScore != null)
        {
            _totalScore.text = record != null ? record.score.ToString("N0") : "-";
        }

        BindScreenshots();
    }

    private static StageRecord StageAt(StageRecord[] stages, int index)
    {
        return stages != null && index < stages.Length ? stages[index] : null;
    }

    /// <summary>
    /// ステージごとに全モジュールのアイコンを並べ直す。記録の無いステージは全部未適用で出す。
    /// ★開くたびに呼ばれるので、前に並べたアイコンを消してから並べる。
    /// </summary>
    private void BindModules(StageRecord[] stages)
    {
        if (_moduleGrids == null)
        {
            return;
        }

        for (int i = 0; i < _moduleGrids.Length; i++)
        {
            Transform grid = _moduleGrids[i];
            if (grid == null)
            {
                continue;
            }

            foreach (Transform icon in grid)
            {
                Destroy(icon.gameObject);
            }

            StageRecord stage = StageAt(stages, i);
            ModuleIconGrid.Build(
                _moduleIconTemplate,
                grid,
                Vector3.zero,
                _catalog,
                stage != null ? stage.modules : null,
                _moduleColumns,
                _moduleIconSpacing,
                _appliedColor,
                _unappliedColor
            );
        }
    }

    /// <summary>
    /// スクリーンショットを枠の大きさに収める。
    /// ★画像ごとに縦横比や解像度が違っても、ここで大きさをそろえるので Prefab を触らなくてよい。
    /// </summary>
    private void BindScreenshots()
    {
        for (int i = 0; i < _screenshotFrames.Length; i++)
        {
            SpriteRenderer frame = _screenshotFrames[i];
            if (frame == null)
            {
                continue;
            }

            Sprite sprite =
                _screenshots != null && i < _screenshots.Length ? _screenshots[i] : null;
            frame.sprite = sprite;
            if (sprite == null)
            {
                continue;
            }

            Vector2 size = sprite.bounds.size;
            float scale = Mathf.Min(_screenshotSize.x / size.x, _screenshotSize.y / size.y);
            frame.transform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
