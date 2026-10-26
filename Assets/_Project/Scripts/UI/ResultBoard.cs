using TMPro;
using UnityEngine;

/// <summary>
/// リザルト画面の中身。Zawa さんの板（result_plane）の上に、ステージごとの撃破数・スクリーンショットと、
/// 総合の撃破数・スコアを載せる。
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

    [Header("総合結果")]
    [SerializeField]
    private TMP_Text _totalKills;

    [SerializeField]
    private TMP_Text _totalScore;

    /// <summary>記録が無い（Sandbox や ContextMenu から開いた）ときは「-」を出す。</summary>
    public void Bind(RunRecord record)
    {
        int[] stageKills = record != null ? record.stageKills : null;
        for (int i = 0; i < _stageKills.Length; i++)
        {
            if (_stageKills[i] == null)
            {
                continue;
            }

            _stageKills[i].text =
                stageKills != null && i < stageKills.Length ? stageKills[i].ToString() : "-";
        }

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
