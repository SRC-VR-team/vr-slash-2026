using UnityEngine;

/// <summary>
/// 船（PlayerRig ごと）を経路に沿って定時間で走らせる（#40）。
/// 敵の残存数は一切見ない。InStage の間だけ進み、Intermission 等では止まる。
/// 曲線計算は持たない：ShipPath(#33) が焼いた細かい Pose[] を「累積距離で線形補間」するだけ。
/// </summary>
public sealed class ShipMover : MonoBehaviour
{
    // ── 加減速（#40）──
    // 速度を「加速 → 巡航 → 減速」の台形にする。0 にすると従来どおりの等速。
    // ★走破時間は変わらない。ta / td をどう変えても _duration 秒で終点に着く。
    [Header("加速にかける秒数")]
    [SerializeField]
    private float _ta = 2f;

    [Header("減速にかける秒数")]
    [SerializeField]
    private float _td = 2f;

    // ── 経路データ（フェーズ開始時に Registry から受け取る）──
    private Pose[] _points;
    private float _duration;
    private float _elapsed;

    // 進みたいか（フェーズで立てるフラグ）。実際に動けるかは _points が取れてから。
    private bool _wantMove;

    private float[] _cumulative;
    private float _totalLength;

    /// <summary>終端に着いたことを報告済みか。★1本の経路につき1回だけ報告する。</summary>
    private bool _reportedStop;

    private void OnEnable() => PhaseManager.OnPhaseChanged += HandlePhaseChanged;

    private void OnDisable() => PhaseManager.OnPhaseChanged -= HandlePhaseChanged;

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.InStage)
        {
            Debug.Log("InStageになったのでします。");
            _wantMove = true;
            _points = null;
        }
        else if (next == GamePhase.Intermission || next == GamePhase.Cleared)
        {
            _wantMove = true;
        }
        else
        {
            _wantMove = false;
            if (next == GamePhase.Title)
            {
                ReturnToDock();
            }
        }
    }

    /// <summary>
    /// Title に戻ったとき、船を Dock へ戻す。
    ///
    /// ★優先するのは StageAnchor(Dock)。器（Stage.prefab）側にあり、
    ///   チャンクと違って破棄されないので、StageStreamer が Clear した後でも必ず引ける。
    ///   位置と向きの両方が取れるのも利点（原点を直書きすると向きが決まらない）。
    ///
    /// アンカーがまだ無い間は #40 の元の規約（Stage1 経路の始点＝Dock）で代替する。
    /// どちらも取れないときは動かさない（Sandbox で Stage が無くても落ちない）。
    /// </summary>
    private void ReturnToDock()
    {
        if (StageAnchorRegistry.TryGet(StageAnchorId.Dock, 0, out Pose dock))
        {
            transform.SetPositionAndRotation(dock.position, dock.rotation);
            return;
        }

        var seg = ShipPathRegistry.GetSegment(1);
        if (seg == null || seg.Points == null || seg.Points.Length == 0)
        {
            return;
        }

        transform.SetPositionAndRotation(seg.Points[0].position, seg.Points[0].rotation);
    }

    private void Update()
    {
        if (!_wantMove)
        {
            return;
        }
        if (_points == null || _points.Length < 2 || _totalLength <= 0)
        {
            var seg = ShipPathRegistry.GetSegment(GameManager.Instance.StageId);
            if (seg == null)
            {
                return;
            }
            _points = seg.Points;
            _duration = seg.Duration;
            _elapsed = 0;
            _reportedStop = false; // 新しい経路になったので報告し直す
            BuildCumulative();
        }
        _elapsed += Time.deltaTime;

        Pose p = Evaluate(Progress(_elapsed));
        transform.SetPositionAndRotation(p.position, p.rotation);

        // ★終端に着いた瞬間を1回だけ報告する。
        //   休息区間で「船が止まってから次へ進む」を成立させるための材料（#47 が判断する）。
        //   ここでフェーズを見て遷移させない。事実だけを渡す（§5.1）。
        if (!_reportedStop && _elapsed >= _duration)
        {
            _reportedStop = true;
            GameManager.Instance?.ReportShipStopped();
        }
    }

    /// <summary>
    /// 経過時間 → 進捗（0..1）。速度が台形（加速 ta → 巡航 → 減速 td）になるよう、
    /// 面積（＝速度の積分）を閉じた式で求める。
    ///
    /// ★状態を持たない純粋な関数にしてある。
    ///   毎フレーム増分を足し込む形にすると、誤差が溜まり、フレームレートに依存し、
    ///   経路を取り直したときのリセット漏れも起きる。
    ///
    /// ★巡航速度 v は自由に決められない。加速でサボった分を取り返す必要があるので
    ///   v = 1 / (D - (ta + td) / 2)。この式を守る限り、ta / td を変えても走破時間は D のまま。
    /// </summary>
    private float Progress(float elapsed)
    {
        if (_duration <= 0f)
        {
            return 1f;
        }

        if (elapsed <= 0f)
        {
            return 0f;
        }

        if (elapsed >= _duration)
        {
            return 1f;
        }

        float ta = Mathf.Max(0f, _ta);
        float td = Mathf.Max(0f, _td);

        // 台形が成立しないとき（加速し切る前に減速が始まる）は比例縮小して収める。
        if (ta + td > _duration)
        {
            float s = _duration / (ta + td);
            ta *= s;
            td *= s;
        }

        float v = 1f / (_duration - (ta + td) * 0.5f); // 巡航速度（進捗/秒）

        // ① 加速区間：速度 v*(e/ta) の積分 ＝ 三角形の面積
        if (elapsed < ta)
        {
            return v * elapsed * elapsed / (2f * ta);
        }

        // ② 巡航区間：加速ぶんの三角形 ＋ 等速の長方形
        if (elapsed < _duration - td)
        {
            return v * ta * 0.5f + v * (elapsed - ta);
        }

        // ③ 減速区間：残りの三角形を 1 から引く（r は残り時間）
        float r = _duration - elapsed;
        return 1f - v * r * r / (2f * td);
    }

    /// <summary>累積距離テーブルを作る。_points 代入直後に1回だけ呼ぶ。</summary>
    private void BuildCumulative()
    {
        _cumulative = new float[_points.Length];
        for (int i = 0; i < _points.Length; i++)
        {
            if (i == 0)
            {
                _cumulative[i] = 0;
            }
            else
            {
                _cumulative[i] =
                    _cumulative[i - 1] + (_points[i].position - _points[i - 1].position).magnitude;
            }
        }
        _totalLength = _cumulative[_points.Length - 1];
    }

    /// <summary>t(0..1) を「全長 × t だけ進んだ地点」に変換し、その区間で位置と向きを補間して返す。</summary>
    private Pose Evaluate(float t)
    {
        if (_points == null || _points.Length < 2 || _totalLength <= 0)
        {
            return new Pose(transform.position, transform.rotation);
        }
        float target = t * _totalLength;
        if (t >= 1)
        {
            return _points[_points.Length - 1];
        }
        else
        {
            int index = 0;
            for (int i = 0; i < _points.Length - 1; i++)
            {
                if (target <= _cumulative[i + 1])
                {
                    index = i;
                    break;
                }
            }
            float f =
                (_cumulative[index + 1] - _cumulative[index] > 0)
                    ? (
                        (target - _cumulative[index])
                        / (_cumulative[index + 1] - _cumulative[index])
                    )
                    : 1f;
            return new Pose(
                Vector3.Lerp(_points[index].position, _points[index + 1].position, f),
                Quaternion.Slerp(_points[index].rotation, _points[index + 1].rotation, f)
            );
        }
    }
}
