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

    // ── 急カーブの減速（VR酔い対策）──
    // 曲がる区間ほど累積距離を水増しして、同じ時間でも進む距離を減らす＝実質的に減速させる。
    // ★_duration（走破時間）は変えない。カーブで遅くなった分、直線区間がわずかに速くなって帳尻が合う。
    [Header("急カーブの減速（VR酔い対策）")]
    [Tooltip("1度の方向転換につき実効距離を何%増やすか。0にすると従来どおり（重み付けなし）")]
    [SerializeField]
    private float _curveSlowdownPerDegree = 0.02f;

    [Tooltip("実効距離の重みの上限。鋭すぎる折れ点で極端に止まらないための安全弁")]
    [SerializeField]
    private float _maxCurveWeight = 4f;

    [Tooltip(
        "重みを均す範囲（前後何点を平均するか）。0だと段差が残る。_sampleSpacingが細かいほど大きめの値が必要"
    )]
    [SerializeField]
    private int _curveSlowdownSmoothRadius = 3;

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

    /// <summary>
    /// 今の移動速度（m/秒）。止まっている間は 0。
    /// スクリューの回転など、見た目の演出が読む。★Dock へ戻すときの瞬間移動は含めない。
    /// </summary>
    public float Speed { get; private set; }

    private void OnEnable() => PhaseManager.OnPhaseChanged += HandlePhaseChanged;

    private void OnDisable() => PhaseManager.OnPhaseChanged -= HandlePhaseChanged;

    private void Start()
    {
        // ★起動直後は Phase が最初から Title なので、OnPhaseChanged が来ない。
        //   そのままだと船は Main.unity に置いた PlayerRig の位置・向きのままになるので、ここで 1 回 Dock に置く。
        if (GameManager.Instance == null || GameManager.Instance.Phase == GamePhase.Title)
        {
            ReturnToDock();
        }
    }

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
            Speed = 0f;
            return;
        }
        if (_points == null || _points.Length < 2 || _totalLength <= 0)
        {
            var seg = ShipPathRegistry.GetSegment(GameManager.Instance.StageId);
            if (seg == null)
            {
                Speed = 0f;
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

        // 速さは「このフレームで進んだ距離 ÷ 時間」。台形の加減速もカーブの減速も、そのまま反映される。
        Speed =
            Time.deltaTime > 0f
                ? Vector3.Distance(transform.position, p.position) / Time.deltaTime
                : 0f;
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

    /// <summary>
    /// 累積距離テーブルを作る。_points 代入直後に1回だけ呼ぶ。
    ///
    /// ★曲がる区間は「実効距離」を水増しする（VR酔い対策）。
    ///   Evaluate() は素の位置補間のまま変えず、この累積値だけを操作することで
    ///   急カーブ区間に多めの時間配分が割かれる＝実質的にそこだけ遅く進む。
    ///
    /// ★重みは1点ずつではなく、前後 _curveSlowdownSmoothRadius 点を平均して使う。
    ///   1点ごとの生の重みをそのまま使うと、直線→カーブの境目で重みが段差状に変わり、
    ///   そこだけ急に減速・加速して見える（酔いの原因が別の形で残る）。
    /// </summary>
    private void BuildCumulative()
    {
        _cumulative = new float[_points.Length];

        // ① まず各区間（i-1 → i）の生の重みを求める。index 0 は未使用。
        var rawWeights = new float[_points.Length];
        for (int i = 1; i < _points.Length; i++)
        {
            float turnAngleDeg = Quaternion.Angle(_points[i - 1].rotation, _points[i].rotation);
            rawWeights[i] = Mathf.Min(1f + turnAngleDeg * _curveSlowdownPerDegree, _maxCurveWeight);
        }

        // ② 近傍区間で移動平均を取り、段差を均してから積み上げる。
        _cumulative[0] = 0;
        for (int i = 1; i < _points.Length; i++)
        {
            float rawDist = (_points[i].position - _points[i - 1].position).magnitude;
            float weight = SmoothedWeight(rawWeights, i, _curveSlowdownSmoothRadius);
            _cumulative[i] = _cumulative[i - 1] + rawDist * weight;
        }

        _totalLength = _cumulative[_points.Length - 1];
    }

    /// <summary>rawWeights[index] を中心に前後 radius 区間の平均を取る。</summary>
    private static float SmoothedWeight(float[] rawWeights, int index, int radius)
    {
        int lo = Mathf.Max(1, index - radius);
        int hi = Mathf.Min(rawWeights.Length - 1, index + radius);

        float sum = 0f;
        int count = 0;
        for (int j = lo; j <= hi; j++)
        {
            sum += rawWeights[j];
            count++;
        }

        return sum / count;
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
