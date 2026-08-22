using UnityEngine;

/// <summary>
/// 船（PlayerRig ごと）を経路に沿って定時間で走らせる（#40）。
/// 敵の残存数は一切見ない。InStage の間だけ進み、Intermission 等では止まる。
/// 曲線計算は持たない：ShipPath(#33) が焼いた細かい Pose[] を「累積距離で線形補間」するだけ。
/// </summary>
public sealed class ShipMover : MonoBehaviour
{
    // ── 経路データ（フェーズ開始時に Registry から受け取る）──
    private Pose[] _points;
    private float _duration;
    private float _elapsed;

    // 進みたいか（フェーズで立てるフラグ）。実際に動けるかは _points が取れてから。
    private bool _wantMove;

    private float[] _cumulative;
    private float _totalLength;

    private void OnEnable() => PhaseManager.OnPhaseChanged += HandlePhaseChanged;

    private void OnDisable() => PhaseManager.OnPhaseChanged -= HandlePhaseChanged;

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.InStage)
        {
            _wantMove = true;
            _points = null;
        }
        else
        {
            _wantMove = false;
            if (next == GamePhase.Title)
            {
                var seg = ShipPathRegistry.GetSegment(1);
                if (seg == null)
                    return;
                Vector3 position = seg.Points[0].position;
                Quaternion rotation = seg.Points[0].rotation;
                transform.SetPositionAndRotation(position, rotation);
            }
        }
    }

    private void Update()
    {
        if (!_wantMove)
            return;

        if (_points == null || _points.Length < 2 || _totalLength <= 0)
        {
            var seg = ShipPathRegistry.GetSegment(GameManager.Instance.StageId);
            if (seg == null)
                return;
            _points = seg.Points;
            _duration = seg.Duration;
            _elapsed = 0;
            BuildCumulative();
        }
        _elapsed += Time.deltaTime;
        float t = (_duration > 0) ? Mathf.Clamp01(_elapsed / _duration) : 1f;
        Pose p = Evaluate(t);
        transform.SetPositionAndRotation(p.position, p.rotation);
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
