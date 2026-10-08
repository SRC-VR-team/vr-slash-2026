using UnityEngine;

/// <summary>
/// 動きながら水面に触れるものに付けて、波紋を出す（#57 の水面）。
///
/// 剣の刃先・敵・船など、対象ごとにスクリプトを書き換えずに済むよう部品にしてある。
/// 付ける相手の Transform が水面付近にあるときだけ波紋を出す。
///
/// 2つの出し方がある。
///   ・水面を<b>くぐった瞬間</b>（剣が水を切る）… _emitOnCross
///   ・水面付近を<b>移動している間</b>（敵が泳ぐ）… _emitWhileMoving
///
/// ★波紋の枠は 16 個しかない（WaterRipples.MaxRipples）。
///   間引かずに毎フレーム出すと、枠を食い潰して他の波紋がすぐ消える。
///   だから距離と時間の両方で絞っている。
/// </summary>
public sealed class WaterRippleEmitter : MonoBehaviour
{
    [Header("水面の高さ（ワールド Y）。★#40 の契約は 0")]
    [SerializeField]
    private float _waterlineY = 0f;

    [Header("この高さの範囲にいるときだけ出す（m）")]
    [SerializeField]
    private float _surfaceTolerance = 0.35f;

    [Header("水面をくぐった瞬間に出す（剣・落下）")]
    [SerializeField]
    private bool _emitOnCross = true;

    [SerializeField]
    private float _crossStrength = 1.5f;

    [Header("水面付近を移動している間、間隔をあけて出す（敵・船）")]
    [SerializeField]
    private bool _emitWhileMoving;

    [SerializeField]
    private float _moveStrength = 0.5f;

    [Tooltip("これだけ動いたら1回出す（m）")]
    [SerializeField]
    private float _moveDistance = 0.6f;

    [Tooltip("連続で出さないための最短間隔（秒）")]
    [SerializeField]
    private float _minInterval = 0.15f;

    private Vector3 _lastEmitPosition;
    private float _lastEmitTime = float.NegativeInfinity;

    /// <summary>前フレームは水面より上だったか。★くぐった瞬間の検出に使う。</summary>
    private bool _wasAbove;

    private void OnEnable()
    {
        _lastEmitPosition = transform.position;
        _wasAbove = transform.position.y >= _waterlineY;
    }

    private void Update()
    {
        WaterRipples ripples = WaterRipples.Instance;
        if (ripples == null)
        {
            return; // 水面が無いシーンでも落ちない
        }

        Vector3 now = transform.position;
        bool isAbove = now.y >= _waterlineY;

        // ---- 水面をくぐった瞬間 ------------------------------------------
        // ★上→下 と 下→上 の両方で出す。剣は振り下ろしても振り上げても水を切る。
        if (_emitOnCross && isAbove != _wasAbove && CanEmit())
        {
            Emit(ripples, now, _crossStrength);
        }

        _wasAbove = isAbove;

        // ---- 水面付近を移動している間 ------------------------------------
        if (!_emitWhileMoving)
        {
            return;
        }

        if (Mathf.Abs(now.y - _waterlineY) > _surfaceTolerance)
        {
            return; // 水面から離れている
        }

        // ★距離と時間の両方で絞る。
        //   距離だけだと、速い物が1フレームで何度も条件を満たす。
        //   時間だけだと、止まっている物が出し続ける。
        if ((now - _lastEmitPosition).sqrMagnitude < _moveDistance * _moveDistance)
        {
            return;
        }

        if (!CanEmit())
        {
            return;
        }

        Emit(ripples, now, _moveStrength);
    }

    private bool CanEmit()
    {
        return Time.time - _lastEmitTime >= _minInterval;
    }

    private void Emit(WaterRipples ripples, Vector3 position, float strength)
    {
        // 波紋は水面上で起きる。高さは使われないが、意味を合わせて渡す。
        position.y = _waterlineY;

        ripples.AddRipple(position, strength);

        _lastEmitPosition = position;
        _lastEmitTime = Time.time;
    }
}
