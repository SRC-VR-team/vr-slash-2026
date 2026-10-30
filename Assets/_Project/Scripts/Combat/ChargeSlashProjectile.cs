using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class ChargeSlashProjectile : MonoBehaviour
{
    private readonly HashSet<IDamageable> _hitTargets = new HashSet<IDamageable>();
    private RaycastHit[] _hitBuffer = new RaycastHit[16];

    [SerializeField]
    private ChargeSlashEffect _slashEffect;

    [Tooltip(
        "当たり判定の、面の法線方向の厚み（振りの面での広がりに対する割合）。\n三日月は振った面に沿って薄いので、判定も同じ向きに薄くする"
    )]
    [SerializeField, Range(0.01f, 1f)]
    private float _thicknessRatio = 0.2f;

    private Vector3 _direction;
    private Vector3 _damageNormal;
    private float _damage;
    private float _distance;
    private float _speed;
    private float _radius;
    private float _travelled;
    private LayerMask _damageableMask;
    private bool _launched;

    public void Launch(
        Vector3 direction,
        Vector3 slashDirection,
        Vector3 cutPlaneNormal,
        float damage,
        float distance,
        float speed,
        float radius,
        LayerMask damageableMask
    )
    {
        _direction = direction.sqrMagnitude > 0.000001f ? direction.normalized : transform.forward;
        _damageNormal =
            cutPlaneNormal.sqrMagnitude > 0.000001f ? cutPlaneNormal.normalized : -_direction;
        _damage = Mathf.Max(0f, damage);
        _distance = Mathf.Max(0f, distance);
        _speed = Mathf.Max(0f, speed);
        _radius = Mathf.Max(0f, radius);
        _damageableMask = damageableMask;
        _travelled = 0f;
        _hitTargets.Clear();
        transform.rotation = SlashRotation(_direction, slashDirection, _damageNormal);
        _launched = true;
        if (_slashEffect != null)
        {
            // 弾の子のままだと弾と一緒に動き、斬撃が1つ付いて回るだけになる。
            // 発射時の位置と向きで切り離し、弾の通り道へ斬撃を順に置かせる。
            _slashEffect.transform.SetParent(null, true);
            _slashEffect.Play(transform);
        }
    }

    private void Update()
    {
        if (!_launched)
            return;

        float step = Mathf.Min(_speed * Time.deltaTime, _distance - _travelled);
        if (step > 0f)
            HitAlongPath(step);

        transform.position += _direction * step;
        _travelled += step;
        if (_travelled >= _distance || _speed <= 0f)
            Finish();
    }

    /// <summary>
    /// 進んだぶんだけ判定する。判定は三日月と同じ向きの薄い板：
    /// 振りの面（ローカル X・Y。+Y が飛ぶ方向）には半径ぶん広げ、面の法線（ローカル Z）には薄くする。
    /// ★向きは Launch の SlashRotation で決めた transform.rotation をそのまま使う。
    /// </summary>
    private void HitAlongPath(float step)
    {
        Vector3 halfExtents = new Vector3(_radius, _radius, _radius * _thicknessRatio);
        int count;
        while (true)
        {
            count = Physics.BoxCastNonAlloc(
                transform.position,
                halfExtents,
                _direction,
                _hitBuffer,
                transform.rotation,
                step,
                _damageableMask,
                QueryTriggerInteraction.Collide
            );
            if (count < _hitBuffer.Length)
                break;

            Array.Resize(ref _hitBuffer, _hitBuffer.Length * 2);
        }

        for (int i = 0; i < count; i++)
        {
            Collider collider = _hitBuffer[i].collider;
            if (collider == null)
                continue;

            IDamageable target = collider.GetComponentInParent<IDamageable>();
            if (target == null || !_hitTargets.Add(target))
                continue;

            Vector3 point = collider.ClosestPoint(transform.position);
            target.TakeDamage(
                new DamageInfo(
                    _damage,
                    point,
                    _damageNormal,
                    DamageType.Sword,
                    DamageSource.SwordCharge
                )
            );
            if (target.BuildsCombo)
            {
                GameManager.Instance?.ReportHitLanded(DamageType.Sword);

                // ★飛ぶ斬撃も近接の斬撃と同じヒット音にする。
                GameManager.Instance?.RequestSe(SeId.SlashHit, point);
            }
        }

        Array.Clear(_hitBuffer, 0, count);
    }

    /// <summary>
    /// エフェクトの軸（ローカル XY が振りの面、+Y が飛ぶ方向、+Z が面の法線）に合わせた向き。
    /// 面は刃が通った切断面を優先し、取れないときだけ振りの速度から作る。
    /// </summary>
    private static Quaternion SlashRotation(
        Vector3 travelDirection,
        Vector3 swingDirection,
        Vector3 cutPlaneNormal
    )
    {
        Vector3 up = travelDirection.normalized;
        Vector3 normal = Vector3.ProjectOnPlane(cutPlaneNormal, up);
        if (normal.sqrMagnitude < 0.01f)
            normal = Vector3.Cross(Vector3.ProjectOnPlane(swingDirection, up), up);
        if (normal.sqrMagnitude < 0.000001f)
            normal = Vector3.Cross(Vector3.ProjectOnPlane(Vector3.right, up), up);
        normal.Normalize();

        // 法線の符号で弧の左右が決まる。ローカル +X が振った向きになるよう揃える。
        if (Vector3.Dot(Vector3.Cross(up, normal), swingDirection) < 0f)
            normal = -normal;
        return Quaternion.LookRotation(normal, up);
    }

    private void Finish()
    {
        if (_slashEffect != null)
        {
            ChargeSlashEffect effect = _slashEffect;
            _slashEffect = null;
            effect.EndEmission();
            // 置いた斬撃が消え終わってから破棄し、発射ごとにエフェクトが残り続けないようにする。
            Destroy(effect.gameObject, effect.Duration + 0.1f);
        }

        Destroy(gameObject);
    }

    private void OnDisable()
    {
        if (_slashEffect == null)
            return;

        _slashEffect.Stop();
        if (_launched)
        {
            // 発射後は切り離しているので、弾と一緒には消えない。
            Destroy(_slashEffect.gameObject);
            _slashEffect = null;
        }
    }
}
