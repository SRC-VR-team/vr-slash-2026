using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>敵を追尾し、スイープ判定で命中を銃へ報告するホーミング弾。</summary>
public sealed class HomingProjectile : MonoBehaviour
{
    [Header("飛翔")]
    [SerializeField, Min(0f)] private float _speed = 15f;
    [SerializeField, Min(0.01f)] private float _lifetime = 3f;
    [SerializeField, Min(0.01f)] private float _maxDistance = 10f;
    [SerializeField, Min(0f)] private float _turnSpeed = 540f;

    [Header("追尾・判定")]
    [SerializeField, Min(0.01f)] private float _lockOnRadius = 10f;
    [SerializeField, Min(0.01f)] private float _searchInterval = 0.1f;
    [SerializeField, Min(0f)] private float _collisionRadius = 0.04f;

    private struct TargetCandidate
    {
        public IDamageable Target;
        public Collider Collider;
        public float DistanceSquared;
    }

    private readonly Dictionary<IDamageable, TargetCandidate> _targetCandidates =
        new Dictionary<IDamageable, TargetCandidate>();
    private Collider[] _overlapBuffer = new Collider[32];

    private GameObject _poolPrefab;
    private IShotHitReceiver _receiver;
    private Action<HomingProjectile> _onFinished;
    private IDamageable _target;
    private Collider _targetCollider;
    private LayerMask _damageableMask;
    private Vector3 _direction;
    private float _damage;
    private float _elapsed;
    private float _distanceTravelled;
    private float _searchTimer;
    private bool _launched;
    private bool _checkInitialOverlap;

    internal GameObject PoolPrefab => _poolPrefab;

    /// <summary>
    /// プールから取得した弾を新しい射撃情報で初期化する。
    /// 前回の対象・寿命・移動距離・受け口をすべて破棄してから再利用する。
    /// </summary>
    public bool Launch(
        in ShotSpec spec,
        IShotHitReceiver receiver,
        LayerMask damageableMask,
        GameObject poolPrefab,
        Action<HomingProjectile> onFinished)
    {
        if (receiver == null || poolPrefab == null || onFinished == null)
            return false;

        _target = null;
        _targetCollider = null;
        _receiver = receiver;
        _damageableMask = damageableMask;
        _poolPrefab = poolPrefab;
        _onFinished = onFinished;
        _damage = Mathf.Max(0f, spec.Damage);
        _elapsed = 0f;
        _distanceTravelled = 0f;
        _searchTimer = 0f;
        _checkInitialOverlap = true;
        _direction = spec.Direction.sqrMagnitude > 0.000001f
            ? spec.Direction.normalized
            : transform.forward;
        if (_direction.sqrMagnitude < 0.000001f)
            _direction = Vector3.forward;

        transform.SetPositionAndRotation(
            spec.Origin,
            Quaternion.LookRotation(_direction, Vector3.up));

        _launched = true;
        TryAcquireTarget();
        return true;
    }

    /// <summary>武器の無効化・フェーズ終了で飛翔を直ちに止める。</summary>
    public void Cancel()
    {
        Finish();
    }

    private void Update()
    {
        if (!_launched)
            return;

        if (_receiver == null || (_receiver is UnityEngine.Object receiverObject && receiverObject == null))
        {
            Finish();
            return;
        }

        if (_checkInitialOverlap)
        {
            _checkInitialOverlap = false;
            if (TryHandleInitialOverlap())
                return;
        }

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        if (!IsUsableTarget(_target, _targetCollider))
        {
            _target = null;
            _targetCollider = null;
            _searchTimer = 0f;
        }

        if (_target != null)
        {
            Vector3 closestPoint = _targetCollider.ClosestPoint(transform.position);
            float radiusSquared = _lockOnRadius * _lockOnRadius;
            if ((closestPoint - transform.position).sqrMagnitude > radiusSquared)
            {
                _target = null;
                _targetCollider = null;
                _searchTimer = 0f;
            }
        }

        if (_target == null)
        {
            _searchTimer -= deltaTime;
            if (_searchTimer <= 0f)
                TryAcquireTarget();
        }

        if (_target != null)
            TurnTowardTarget(deltaTime);

        float remainingLife = Mathf.Max(0f, _lifetime - _elapsed);
        float remainingDistance = Mathf.Max(0f, _maxDistance - _distanceTravelled);
        float travelDistance = Mathf.Min(
            Mathf.Max(0f, _speed * deltaTime),
            Mathf.Min(remainingDistance, _speed * remainingLife));

        if (travelDistance > 0f && Physics.SphereCast(
                transform.position,
                Mathf.Max(0f, _collisionRadius),
                _direction,
                out RaycastHit hit,
                travelDistance,
                _damageableMask))
        {
            Vector3 normal = hit.normal.sqrMagnitude > 0.000001f
                ? hit.normal.normalized
                : -_direction;
            ReportHit(hit.collider, hit.point, normal);

            transform.position += _direction * hit.distance;
            Finish();
            return;
        }

        transform.position += _direction * travelDistance;
        _distanceTravelled += travelDistance;
        _elapsed += deltaTime;
        if (_elapsed >= _lifetime || _distanceTravelled >= _maxDistance)
            Finish();
    }

    private void TurnTowardTarget(float deltaTime)
    {
        Vector3 targetPoint = _targetCollider.ClosestPoint(transform.position);
        Vector3 toTarget = targetPoint - transform.position;
        if (toTarget.sqrMagnitude < 0.000001f)
            return;

        _direction = Vector3.RotateTowards(
                _direction,
                toTarget.normalized,
                Mathf.Max(0f, _turnSpeed) * Mathf.Deg2Rad * deltaTime,
                0f)
            .normalized;
        if (_direction.sqrMagnitude > 0.000001f)
            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
    }

    private bool TryHandleInitialOverlap()
    {
        int count;
        while (true)
        {
            count = Physics.OverlapSphereNonAlloc(
                transform.position,
                Mathf.Max(0f, _collisionRadius),
                _overlapBuffer,
                _damageableMask);
            if (count < _overlapBuffer.Length)
                break;

            Array.Resize(ref _overlapBuffer, _overlapBuffer.Length * 2);
        }

        Collider hitCollider = null;
        Vector3 hitPoint = transform.position;
        float nearestDistanceSquared = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            Collider candidate = _overlapBuffer[i];
            if (candidate == null || !candidate.enabled || !candidate.gameObject.activeInHierarchy)
                continue;

            Vector3 point = candidate.ClosestPoint(transform.position);
            float distanceSquared = (point - transform.position).sqrMagnitude;
            if (distanceSquared >= nearestDistanceSquared)
                continue;

            nearestDistanceSquared = distanceSquared;
            hitCollider = candidate;
            hitPoint = point;
        }

        Array.Clear(_overlapBuffer, 0, count);
        if (hitCollider == null)
            return false;

        Vector3 normal = transform.position - hitPoint;
        normal = normal.sqrMagnitude > 0.000001f
            ? normal.normalized
            : -_direction;
        ReportHit(hitCollider, hitPoint, normal);
        Finish();
        return true;
    }

    private void ReportHit(Collider hitCollider, Vector3 point, Vector3 normal)
    {
        // Damageableレイヤー上の対象にはBuildsComboの値によらず報告し、コンボ可否は共通処理側に委ねる。
        IDamageable hitTarget = hitCollider.GetComponentInParent<IDamageable>();
        if (!IsAliveUnityTarget(hitTarget))
            return;

        var hitContext = new HitContext(
            point,
            normal,
            hitTarget,
            _damage,
            WeaponKind.Gun,
            ShotKind.Homing);
        _receiver.ReportShotHit(in hitContext);
    }

    private void TryAcquireTarget()
    {
        _searchTimer = Mathf.Max(0.01f, _searchInterval);
        _targetCandidates.Clear();

        float radius = Mathf.Max(0.01f, _lockOnRadius);
        int count;
        while (true)
        {
            count = Physics.OverlapSphereNonAlloc(
                transform.position,
                radius,
                _overlapBuffer,
                _damageableMask);
            if (count < _overlapBuffer.Length)
                break;

            Array.Resize(ref _overlapBuffer, _overlapBuffer.Length * 2);
        }

        Vector3 origin = transform.position;
        float radiusSquared = radius * radius;
        for (int i = 0; i < count; i++)
        {
            Collider candidateCollider = _overlapBuffer[i];
            if (candidateCollider == null)
                continue;

            IDamageable candidate = candidateCollider.GetComponentInParent<IDamageable>();
            if (!IsUsableTarget(candidate, candidateCollider))
                continue;

            Vector3 closestPoint = candidateCollider.ClosestPoint(origin);
            float distanceSquared = (closestPoint - origin).sqrMagnitude;
            if (distanceSquared > radiusSquared)
                continue;

            if (_targetCandidates.TryGetValue(candidate, out TargetCandidate existing)
                && existing.DistanceSquared <= distanceSquared)
                continue;

            _targetCandidates[candidate] = new TargetCandidate
            {
                Target = candidate,
                Collider = candidateCollider,
                DistanceSquared = distanceSquared,
            };
        }

        float bestDistanceSquared = float.PositiveInfinity;
        foreach (TargetCandidate candidate in _targetCandidates.Values)
        {
            if (candidate.DistanceSquared >= bestDistanceSquared)
                continue;

            bestDistanceSquared = candidate.DistanceSquared;
            _target = candidate.Target;
            _targetCollider = candidate.Collider;
        }

        Array.Clear(_overlapBuffer, 0, count);
        _targetCandidates.Clear();
    }

    private static bool IsUsableTarget(IDamageable target, Collider collider)
    {
        return IsAliveUnityTarget(target)
            && collider != null
            && collider.enabled
            && collider.gameObject.activeInHierarchy
            && target.BuildsCombo;
    }

    private static bool IsAliveUnityTarget(IDamageable target)
    {
        return target != null
            && (!(target is UnityEngine.Object unityTarget) || unityTarget != null);
    }

    private void Finish()
    {
        if (!_launched)
            return;

        _launched = false;
        _target = null;
        _targetCollider = null;
        _receiver = null;
        _targetCandidates.Clear();
        _checkInitialOverlap = false;

        Action<HomingProjectile> onFinished = _onFinished;
        _onFinished = null;
        onFinished?.Invoke(this);
    }
}
