using UnityEngine;

/// <summary>
/// 船のスクリューを回す。船の速さに合わせて Animator の再生速度を変える。
/// 速さは ShipMover から読むだけで、船の動きには関わらない（見た目だけの演出）。
///
/// 船の速さが _minShipSpeed 以下なら _minPlaybackSpeed、_maxShipSpeed 以上なら _maxPlaybackSpeed。
/// その間は直線で補間する。
/// </summary>
public sealed class ShipScrew : MonoBehaviour
{
    [Header("スクリューの Animator（空なら自分か子から探す）")]
    [SerializeField]
    private Animator _animator;

    [Header("船の速さを読む先（空なら親から探す）")]
    [SerializeField]
    private ShipMover _mover;

    [Header("船の速さの閾値（m/秒）。巡航はおよそ 5.4〜6")]
    [Tooltip("この速さ以下では最低の再生速度")]
    [SerializeField, Min(0f)]
    private float _minShipSpeed = 0f;

    [Tooltip("この速さ以上では最高の再生速度。_minShipSpeed より大きくする")]
    [SerializeField, Min(0f)]
    private float _maxShipSpeed = 6f;

    [Header("アニメーションの再生速度（1 で等倍）")]
    [Tooltip("船が最低速度以下のときの再生速度。0 にすると止まる")]
    [SerializeField, Min(0f)]
    private float _minPlaybackSpeed = 0.2f;

    [Tooltip("船が最高速度以上のときの再生速度")]
    [SerializeField, Min(0f)]
    private float _maxPlaybackSpeed = 2f;

    [Tooltip("再生速度が目標に追いつくまでのおおよその秒数。0 で即座に切り替わる")]
    [SerializeField, Min(0f)]
    private float _smoothTime = 0.3f;

    private float _playbackSpeed;
    private float _playbackVelocity;

    private void Awake()
    {
        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>();
        }

        if (_mover == null)
        {
            _mover = GetComponentInParent<ShipMover>();
        }

        _playbackSpeed = _minPlaybackSpeed;
    }

    private void Update()
    {
        if (_animator == null)
        {
            return;
        }

        float shipSpeed = _mover != null ? _mover.Speed : 0f;
        float t = Mathf.InverseLerp(_minShipSpeed, _maxShipSpeed, shipSpeed);
        float target = Mathf.Lerp(_minPlaybackSpeed, _maxPlaybackSpeed, t);

        // ★止まった瞬間・動き出した瞬間に回転が急に変わらないよう、少しずつ追いつかせる。
        //   経路の切り替わりで1フレームだけ速さが跳ねても、ここで均される。
        _playbackSpeed =
            _smoothTime > 0f
                ? Mathf.SmoothDamp(_playbackSpeed, target, ref _playbackVelocity, _smoothTime)
                : target;
        _animator.speed = _playbackSpeed;
    }
}
