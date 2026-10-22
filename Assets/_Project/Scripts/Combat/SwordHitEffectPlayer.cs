using System;
using UnityEngine;

/// <summary>
/// 剣が敵に命中したときに斬撃ヒットエフェクト（E-14）を再生する（#206）。
/// エフェクトのPrefabを最初に生成して使い回し、位置・向き・親は命中ごとに設定する。
/// </summary>
[DisallowMultipleComponent]
public sealed class SwordHitEffectPlayer : MonoBehaviour
{
    private const float SurfaceOffset = 0.02f;

    [Header("エフェクト")]
    [SerializeField]
    private EnemySlashHitEffect _hitEffectPrefab;

    [Tooltip("同時に持つインスタンス数。上限を超えたら古いものから使い回す")]
    [SerializeField, Min(1)]
    private int _instanceCount = 8;

    [Header("命中・振りの参照")]
    [SerializeField]
    private SwordWeapon _swordWeapon;

    private EnemySlashHitEffect[] _instances;
    private int _nextIndex;

    /// <summary>作ったインスタンス数。再生中に増えないことの確認に使う。</summary>
    public int InstanceCount => _instances != null ? _instances.Length : 0;

    /// <summary>命中した標的へエフェクトを配置した直後に通知する（検証用）。</summary>
    public event Action<SwordHit, EnemySlashHitEffect> EffectPlayed;

    /// <summary>いま再生中のインスタンス数。</summary>
    public int PlayingCount
    {
        get
        {
            if (_instances == null)
                return 0;

            int count = 0;
            for (int i = 0; i < _instances.Length; i++)
            {
                if (_instances[i] != null && _instances[i].IsPlaying)
                    count++;
            }

            return count;
        }
    }

    private void Awake()
    {
        CreateInstances();
    }

    private void Update()
    {
        RestoreStoppedInstances();
    }

    private void OnEnable()
    {
        if (_swordWeapon != null)
            _swordWeapon.OnHitLanded += HandleHitLanded;
    }

    private void OnDisable()
    {
        if (_swordWeapon != null)
            _swordWeapon.OnHitLanded -= HandleHitLanded;
        StopAll();
    }

    private void OnDestroy()
    {
        StopAll();
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            if (_instances[i] == null)
                continue;

            if (Application.isPlaying)
                Destroy(_instances[i].gameObject);
            else
                DestroyImmediate(_instances[i].gameObject);
        }

        _instances = null;
    }

    private void CreateInstances()
    {
        if (_hitEffectPrefab == null)
        {
            Debug.LogError(
                "[SwordHitEffectPlayer] 敵斬撃ヒットエフェクトのPrefabが未設定です。",
                this
            );
            return;
        }

        int count = Mathf.Max(1, _instanceCount);
        _instances = new EnemySlashHitEffect[count];
        for (int i = 0; i < count; i++)
        {
            EnemySlashHitEffect instance = Instantiate(
                _hitEffectPrefab,
                transform.position,
                transform.rotation
            );
            instance.name = _hitEffectPrefab.name + " (Sword " + i + ")";
            instance.Stop();
            _instances[i] = instance;
        }
    }

    private void HandleHitLanded(SwordHit hit)
    {
        // SwordWeapon は IDamageable 全般へ通知するため、敵以外には出さない。
        if (hit.Target == null || !hit.Target.BuildsCombo)
            return;

        // ★音はエフェクトの Prefab が未設定でも鳴らすので、下の早期 return より先に頼む。
        GameManager.Instance?.RequestSe(SeId.SlashHit, hit.HitPoint);

        if (_instances == null || _instances.Length == 0)
            return;

        Vector3 slashDirection = hit.Swing.TipVelocity;
        if (slashDirection.sqrMagnitude <= 0.000001f)
            slashDirection = hit.Swing.TipPosition - hit.Swing.PreviousTipPosition;
        if (slashDirection.sqrMagnitude <= 0.000001f)
            return;

        Vector3 surfacePoint = hit.NearSurfacePoint;
        if (surfacePoint.sqrMagnitude <= 0.000001f)
            surfacePoint = hit.HitPoint;

        Vector3 surfaceNormal = surfacePoint - hit.TargetCenter;
        if (surfaceNormal.sqrMagnitude <= 0.000001f)
            surfaceNormal = -slashDirection;
        surfaceNormal.Normalize();

        EnemySlashHitEffect instance = TakeInstance();
        if (instance == null)
            return;

        Transform targetTransform = GetTargetTransform(hit.Target);
        instance.transform.SetParent(targetTransform != null ? targetTransform : transform, true);
        instance.transform.position = surfacePoint + surfaceNormal * SurfaceOffset;

        Vector3 parentScale =
            instance.transform.parent != null ? instance.transform.parent.lossyScale : Vector3.one;
        instance.transform.localScale = new Vector3(
            1f / SafeScale(parentScale.x),
            1f / SafeScale(parentScale.y),
            1f / SafeScale(parentScale.z)
        );

        instance.Play(slashDirection, surfaceNormal);
        EffectPlayed?.Invoke(hit, instance);
    }

    private static Transform GetTargetTransform(IDamageable target)
    {
        Component component = target as Component;
        return component != null ? component.transform : null;
    }

    private EnemySlashHitEffect TakeInstance()
    {
        // 敵の破棄で子のエフェクトも破棄されるため、空いた枠を詰めて作り直す。
        RemoveDestroyedInstances();

        if (_instances == null || _instances.Length == 0)
            return null;

        if (_nextIndex >= _instances.Length)
            _nextIndex = 0;

        for (int i = 0; i < _instances.Length; i++)
        {
            int index = (_nextIndex + i) % _instances.Length;
            EnemySlashHitEffect candidate = _instances[index];
            if (candidate != null && !candidate.IsPlaying)
            {
                _nextIndex = (index + 1) % _instances.Length;
                return candidate;
            }
        }

        EnemySlashHitEffect instance = _instances[_nextIndex];
        _nextIndex = (_nextIndex + 1) % _instances.Length;
        return instance;
    }

    private void RemoveDestroyedInstances()
    {
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            if (_instances[i] != null)
                continue;

            EnemySlashHitEffect replacement = Instantiate(
                _hitEffectPrefab,
                transform.position,
                transform.rotation
            );
            replacement.name = _hitEffectPrefab.name + " (Sword " + i + ")";
            replacement.Stop();
            _instances[i] = replacement;
        }
    }

    private void RestoreStoppedInstances()
    {
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            EnemySlashHitEffect instance = _instances[i];
            if (instance == null || instance.IsPlaying || instance.transform.parent == transform)
                continue;

            instance.transform.SetParent(transform, true);
        }
    }

    private void StopAll()
    {
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            if (_instances[i] != null)
                _instances[i].Stop();
        }
    }

    private static float SafeScale(float value)
    {
        return Mathf.Abs(value) < 0.0001f ? 1f : value;
    }
}
