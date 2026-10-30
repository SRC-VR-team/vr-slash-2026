using UnityEngine;

/// <summary>
/// 敵の移動（#44）。<b>「どう動くか」だけ</b>を持ち、「今どうすべきか」は EnemyBrain が決める。
///
/// ★NavMesh は使わない（船が動く／グレーボックスが変わる／Bake の再生成がコンフリクトする）。
/// ★水面に浮いて水平移動する。底を歩かない。Y は完全にこのクラスが決める（重力は使わない）。
/// </summary>
public sealed class EnemyMotor : MonoBehaviour
{
    [Header("数値（速度・水面高さ・取り付き距離）")]
    [SerializeField]
    private EnemyData _data;

    [Header("水面での上下の揺れ")]
    [SerializeField]
    private float _bobAmplitude = 0.06f;

    [SerializeField]
    private float _bobSpeed = 1.2f;

    [Header("向きを変える速さ（度/秒）")]
    [SerializeField]
    private float _turnSpeed = 360f;

    [Header("到達したとみなす距離（m）")]
    [SerializeField]
    private float _arriveDistance = 0.05f;

    [Header("取り付く位置のばらつき（度）。円周上の一番近い点から ± この角度だけずらす")]
    [SerializeField]
    private float _approachAngleJitter = 30f;

    /// <summary>
    /// 取り付く位置の、<b>プレイヤーのローカル空間での</b>オフセット。
    /// ワールド固定にすると、船が曲がった瞬間に「後ろ」だったはずの位置が横や前になる。
    /// </summary>
    private Vector3 _localApproachOffset;

    /// <summary>_localApproachOffset を決めたか。追いかけ始めた最初のフレームで1回だけ決める。</summary>
    private bool _hasApproachOffset;

    /// <summary>個体ごとの揺れの位相。全員同じだと人形が並んでいるように見える。</summary>
    private float _bobPhase;

    private EnemyBrain.EnemyState _state = EnemyBrain.EnemyState.Idle;

    /// <summary>状態は EnemyBrain が決めて渡す。Motor 側から状態を変えない。</summary>
    public void SetState(EnemyBrain.EnemyState state)
    {
        _state = state;
    }

    private void Awake()
    {
        _bobPhase = Random.Range(0f, Mathf.PI * 2f);
    }

    /// <summary>
    /// 取り付く位置を決める。プレイヤーを中心とした半径 KeepDistance の円周上で、
    /// <b>敵から一番近い点</b>に ±_approachAngleJitter 度の乱数を足した点。
    /// ★一番近い点だけだと、同じ方向から来た敵が同じ点に重なる。乱数でばらけさせる。
    /// ★わざわざ回り込まないので、来た側にそのまま取り付く。
    /// </summary>
    private void DecideApproachOffset(Transform target)
    {
        // プレイヤーのローカル空間で見た、プレイヤー → 敵 の向き（水平のみ）
        Vector3 local =
            Quaternion.Inverse(target.rotation) * (transform.position - target.position);
        local.y = 0f;

        float angle =
            local.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(local.z, local.x)
                : Random.Range(0f, Mathf.PI * 2f); // 真上に居て向きが決まらないときは適当に
        angle += Random.Range(-_approachAngleJitter, _approachAngleJitter) * Mathf.Deg2Rad;

        float keep = _data != null ? _data.KeepDistance : 1f;
        _localApproachOffset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * keep;
        _hasApproachOffset = true;
    }

    private void Update()
    {
        if (_state == EnemyBrain.EnemyState.Chase || _state == EnemyBrain.EnemyState.Attack)
        {
            Chase();
        }

        // 止まっていても浮いて揺れる。Y は常にここが決める。
        ApplyBobbing();
    }

    private void Chase()
    {
        Transform target = PlayerRegistry.Player;
        if (target == null)
        {
            return; // Sandbox でプレイヤーが居なくても落ちない
        }

        if (!_hasApproachOffset)
        {
            DecideApproachOffset(target);
        }

        // ★オフセットをプレイヤーの向きで回す。これで船が曲がっても「後ろ」に居続ける。
        Vector3 chaseAt = target.position + target.rotation * _localApproachOffset;

        Vector3 dir = chaseAt - transform.position;
        dir.y = 0f; // ★水平のみ。Y を追うと頭上に浮いて VR で不快なうえ当たらない

        float speed = _data != null ? _data.Speed : 0f;
        if (dir.sqrMagnitude > _arriveDistance * _arriveDistance)
        {
            Vector3 step = dir.normalized * speed * Time.deltaTime;

            // 行き過ぎないように、残り距離を上限にする
            if (step.sqrMagnitude > dir.sqrMagnitude)
            {
                step = dir;
            }

            transform.position += step;
        }
        Vector3 lookAt = target.position - transform.position;
        FaceHorizontally(lookAt);
    }

    /// <summary>
    /// 進行方向を向く。<b>Y だけ回す</b>（LookAt をそのまま使うと敵が上下に傾く）。
    /// </summary>
    private void FaceHorizontally(Vector3 dir)
    {
        dir.y = 0;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return; // ほぼ真上から見て同じ位置。向きを決められないので今の向きを保つ
        }
        Quaternion look = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            look,
            _turnSpeed * Time.deltaTime
        );
    }

    /// <summary>Y は水面に固定し、揺れを足すだけ。</summary>
    private void ApplyBobbing()
    {
        float waterline = _data != null ? _data.WaterlineOffset : 0f;

        Vector3 p = transform.position;
        p.y = waterline + Mathf.Sin((Time.time + _bobPhase) * _bobSpeed) * _bobAmplitude;
        transform.position = p;
    }
}
