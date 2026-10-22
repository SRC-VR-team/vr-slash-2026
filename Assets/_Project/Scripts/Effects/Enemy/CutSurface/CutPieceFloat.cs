using UnityEngine;

/// <summary>
/// 切断された破片を、しばらく水面の上でゆっくり離れさせてから沈める。
///
/// ★重力のままだと、敵はもともと水面ぎりぎり（WaterlineOffset）にいるので、
///   破片は 0.3〜0.5 秒で水の中へ沈み、赤熱から冷えていく断面がほとんど見えない。
///   浮いている間は重力を切り、空気抵抗で減速させて、断面が冷えきるころに沈める。
/// </summary>
public sealed class CutPieceFloat : MonoBehaviour
{
    private Rigidbody _body;
    private float _sinkAt;

    /// <param name="floatSeconds">浮かせておく秒数。過ぎたら重力を戻して沈める</param>
    /// <param name="damping">浮いている間の空気抵抗。大きいほどすぐ止まる</param>
    public void Begin(Rigidbody body, float floatSeconds, float damping)
    {
        _body = body;
        _sinkAt = Time.time + Mathf.Max(0f, floatSeconds);

        _body.useGravity = false;
        _body.linearDamping = Mathf.Max(0f, damping);
        _body.angularDamping = Mathf.Max(0.05f, damping);
        enabled = true;
    }

    private void Update()
    {
        if (_body == null || Time.time < _sinkAt)
        {
            return;
        }

        _body.useGravity = true;
        _body.linearDamping = 0f;
        _body.angularDamping = 0.05f;

        // ★浮いている間に止まった Rigidbody は眠っていて、重力を戻しただけでは動き出さない。
        //   起こさないと、沈まずにその場で浮いたまま残る。
        _body.WakeUp();
        enabled = false;
    }
}
