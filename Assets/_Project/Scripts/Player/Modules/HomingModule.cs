using System.Collections.Generic;
using UnityEngine;

/// <summary>通常弾に加えて、最寄りの敵を追うホーミング弾を連射する。</summary>
public sealed class HomingModule : MonoBehaviour, IWeaponModule
{
    [SerializeField] private Transform _firePoint;

    [Header("ホーミング弾")]
    [SerializeField, Min(0.01f)] private float _shotsPerSecond = 10f;
    [SerializeField, Min(0f)] private float _damage = 2f;
    [SerializeField, Min(0f)] private float _spreadAngle = 20f;
    [SerializeField, Min(0.01f)] private float _resetThreshold = 0.75f;
    [SerializeField] private GameObject _projectilePrefab;

    private bool _hasFired;
    private float _lastFireTime;
    private float _shotAccumulator;

    public void OnFire(in FireContext ctx, List<ShotSpec> shots)
    {
        float now = Time.time;
        bool resetPace = !_hasFired
            || now - _lastFireTime > Mathf.Max(0.01f, _resetThreshold);
        if (resetPace)
        {
            _shotAccumulator = 0f;
            _hasFired = true;
        }
        else
        {
            _shotAccumulator += Mathf.Max(0f, now - _lastFireTime);
        }

        _lastFireTime = now;

        float rate = Mathf.Max(0.01f, _shotsPerSecond);
        int shotCount = Mathf.FloorToInt(_shotAccumulator * rate + 1e-4f);
        if (resetPace && shotCount == 0)
            shotCount = 1;
        if (shotCount <= 0)
            return;

        _shotAccumulator = Mathf.Max(0f, _shotAccumulator - shotCount / rate);
        Vector3 direction = _firePoint != null ? _firePoint.forward : ctx.Direction;
        Vector3 forward = direction.sqrMagnitude > 0.000001f
            ? direction.normalized
            : transform.forward;
        Quaternion aimRotation = Quaternion.LookRotation(forward, Vector3.up);
        Vector3 origin = _firePoint != null ? _firePoint.position : ctx.Origin;
        float maxAngle = Mathf.Clamp(_spreadAngle, 0f, 89f) * Mathf.Deg2Rad;
        float minCosine = Mathf.Cos(maxAngle);

        for (int i = 0; i < shotCount; i++)
        {
            float cosine = Mathf.Lerp(1f, minCosine, Random.value);
            float azimuth = Random.value * Mathf.PI * 2f;
            float sine = Mathf.Sqrt(Mathf.Max(0f, 1f - cosine * cosine));
            Vector3 localDirection = new Vector3(
                sine * Mathf.Cos(azimuth),
                sine * Mathf.Sin(azimuth),
                cosine);

            shots.Add(new ShotSpec
            {
                Kind = ShotKind.Homing,
                Origin = origin,
                Direction = aimRotation * localDirection,
                FirePoint = _firePoint,
                Damage = Mathf.Max(0f, _damage),
                ProjectilePrefab = _projectilePrefab,
                ReplacesBasic = false,
            });
        }
    }
}
