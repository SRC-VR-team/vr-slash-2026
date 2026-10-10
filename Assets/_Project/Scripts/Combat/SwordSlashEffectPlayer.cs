using UnityEngine;
using System;

/// <summary>
/// 剣が敵に命中したときだけ斬撃エフェクト（E-1）を出す（#150）。
///
/// 出す向きの決め方:
///   b = 刃先 − 刃元、v = 命中フレームの刃先速度、n = b × v。
///   ローカル +Y は刃元から標的中心へのベクトルを振りの面へ射影したもの、
///   ローカル +Z は振りの面の法線とする。位置は刃元、倍率は刃元から手前側表面までの距離。
/// インスタンスは Awake で作って使い回す（Prefab は参照で持つ）。
///
/// 置き場所は「剣の子」ではなく船側（<see cref="SwordSwingDetector.MotionReference"/>）の子にする（#150 レビュー指摘 A1）。
/// 船が進むと、剣の子でもワールド直置きでも再生中の0.3秒で弧が取り残されるため。
/// 親のスケールぶんを割って、ワールドの大きさが刃の長さと一致するようにする。
/// </summary>
[DisallowMultipleComponent]
public sealed class SwordSlashEffectPlayer : MonoBehaviour
{
    private const float MinimumWorldScale = 0.1f;

    [Header("エフェクト")]
    [SerializeField]
    private NormalSlashEffect _slashEffectPrefab;

    [SerializeField]
    private EnhancedSlashEffect _enhancedSlashEffectPrefab;

    [Tooltip("同時に持つインスタンス数。順番に使い回す")]
    [SerializeField, Min(1)]
    private int _instanceCount = 3;

    [Header("命中時の見た目")]
    [Tooltip("弧の角度（度）。剣側の初期値は約140度")]
    [SerializeField]
    private float _arcDegrees = 140f;

    [Header("命中・振りの参照")]
    [SerializeField]
    private SwordWeapon _swordWeapon;

    [SerializeField]
    private SwordSwingDetector _swingDetector;

    private NormalSlashEffect[] _instances;
    private EnhancedSlashEffect[] _enhancedInstances;
    private int _nextIndex;
    private int _nextEnhancedIndex;
    private Transform _instancesParent;
    private bool _loggedMissingEnhancedPrefab;

    /// <summary>作ったインスタンス数。増えていないことの確認に使う。</summary>
    public int InstanceCount => _instances != null ? _instances.Length : 0;

    /// <summary>E-2の生成済みインスタンス数。</summary>
    public int EnhancedInstanceCount => _enhancedInstances != null ? _enhancedInstances.Length : 0;

    /// <summary>命中した標的へエフェクトを配置した直後に通知する（Sandbox検証でも使用）。</summary>
    public event Action<SwordHit, NormalSlashEffect> EffectPlayed;

    /// <summary>いま再生中のインスタンス数。</summary>
    public int PlayingCount
    {
        get
        {
            int count = 0;
            if (_instances != null)
            {
                for (int i = 0; i < _instances.Length; i++)
                {
                    if (_instances[i] != null && _instances[i].IsPlaying)
                        count++;
                }
            }
            if (_enhancedInstances != null)
            {
                for (int i = 0; i < _enhancedInstances.Length; i++)
                {
                    if (_enhancedInstances[i] != null && _enhancedInstances[i].IsPlaying)
                        count++;
                }
            }
            return count;
        }
    }

    /// <summary>E-2のいま再生中のインスタンス数。</summary>
    public int EnhancedPlayingCount
    {
        get
        {
            if (_enhancedInstances == null)
                return 0;

            int count = 0;
            for (int i = 0; i < _enhancedInstances.Length; i++)
            {
                if (_enhancedInstances[i] != null && _enhancedInstances[i].IsPlaying)
                    count++;
            }
            return count;
        }
    }

    /// <summary>いまインスタンスをぶら下げている親（船側）。確認用。</summary>
    public Transform InstancesParent => _instancesParent;

    private void Awake()
    {
        CreateInstances();
    }

    private void Start()
    {
        // OVRCameraRig の初期化を待ってから親を決める。
        EnsureInstancesParented();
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
            if (_instances[i] != null)
            {
                // Play を抜けるときは edit mode なので DestroyImmediate を使う（既存エフェクトと同じ扱い）。
                if (Application.isPlaying)
                    Destroy(_instances[i].gameObject);
                else
                    DestroyImmediate(_instances[i].gameObject);
            }
        }
        if (_enhancedInstances != null)
        {
            for (int i = 0; i < _enhancedInstances.Length; i++)
            {
                if (_enhancedInstances[i] == null)
                    continue;

                if (Application.isPlaying)
                    Destroy(_enhancedInstances[i].gameObject);
                else
                    DestroyImmediate(_enhancedInstances[i].gameObject);
            }
        }
        _instances = null;
        _enhancedInstances = null;
    }

    private void CreateInstances()
    {
        if (_slashEffectPrefab == null)
        {
            Debug.LogError("[SwordSlashEffectPlayer] 斬撃エフェクトの Prefab が未設定です。", this);
            return;
        }

        // 剣の子にはしない（Start で船側の子に付け替える）。剣の姿勢とスケールに引きずられないため。
        int count = Mathf.Max(1, _instanceCount);
        _instances = new NormalSlashEffect[count];
        for (int i = 0; i < count; i++)
        {
            NormalSlashEffect instance = Instantiate(
                _slashEffectPrefab,
                transform.position,
                transform.rotation);
            instance.name = _slashEffectPrefab.name + " (Sword " + i + ")";
            // 生成した瞬間に Prefab の OnEnable が1回再生してしまうので、すぐ止めて待機させる。
            instance.SetArcDegrees(_arcDegrees);
            instance.Stop();
            _instances[i] = instance;
        }

        if (_enhancedSlashEffectPrefab == null)
            return;

        _enhancedInstances = new EnhancedSlashEffect[count];
        for (int i = 0; i < count; i++)
        {
            EnhancedSlashEffect instance = Instantiate(
                _enhancedSlashEffectPrefab,
                transform.position,
                transform.rotation);
            instance.name = _enhancedSlashEffectPrefab.name + " (Sword " + i + ")";
            instance.SetArcDegrees(_arcDegrees);
            instance.Stop();
            _enhancedInstances[i] = instance;
        }
    }

    private void HandleHitLanded(SwordHit hit)
    {
        // 裂傷の成功など、モジュール側の演出に置き換わる命中では E-1/E-2 を出さない。
        if (ReplacedByModule(hit.Target))
        {
            EffectReplaced?.Invoke(hit);
            return;
        }

        if (_instances == null || _instances.Length == 0)
            return;

        EnsureInstancesParented();

        SwordSwing swing = hit.Swing;
        Vector3 bladeDirection = swing.BladeDirection;
        Vector3 velocity = swing.TipVelocity;
        if (bladeDirection.sqrMagnitude <= 0.000001f || velocity.sqrMagnitude <= 0.000001f)
            return;

        // 突きは面が決まらないので出さない（設計どおり「振り」だけを対象にする）。
        Vector3 normal = Vector3.Cross(bladeDirection, velocity);
        if (normal.sqrMagnitude <= 0.000001f)
            return;
        normal.Normalize();

        Vector3 rootToTarget = hit.TargetCenter - hit.Swing.RootPosition;
        Vector3 localUp = Vector3.ProjectOnPlane(rootToTarget, normal);
        if (localUp.sqrMagnitude <= 0.000001f)
            localUp = Vector3.ProjectOnPlane(bladeDirection, normal);
        if (localUp.sqrMagnitude <= 0.000001f)
            return;
        localUp.Normalize();

        Quaternion rotation = Quaternion.LookRotation(normal, localUp);
        if (Vector3.Dot(rotation * Vector3.right, velocity) < 0f)
        {
            // 法線の符号を選び直して、ローカル +X（弧が抜けていく側）を進行方向へ向ける。
            rotation = Quaternion.LookRotation(-normal, localUp);
        }

        NormalSlashEffect instance = TakeInstance();
        instance.transform.SetPositionAndRotation(swing.RootPosition, rotation);
        Vector3 rootToSurface = hit.NearSurfacePoint - swing.RootPosition;
        float projectedSurfaceLength = Vector3.ProjectOnPlane(rootToSurface, normal).magnitude;
        float worldScale = Mathf.Max(
            MinimumWorldScale,
            projectedSurfaceLength / NormalSlashEffect.WhiteCoreOuterRadiusRatio);

        // エフェクトは自分の _size で層の大きさを決めるため、ルート側の倍率で刃の長さに合わせる。
        // 親がスケールを持つ場合があるので、ワールドの倍率が刃の長さになるよう割る。
        Vector3 parentScale = _instancesParent != null ? _instancesParent.lossyScale : Vector3.one;
        if (UsesEnhancedSlash())
        {
            if (_enhancedInstances == null || _enhancedInstances.Length == 0)
            {
                if (!_loggedMissingEnhancedPrefab)
                {
                    _loggedMissingEnhancedPrefab = true;
                    Debug.LogWarning(
                        "[SwordSlashEffectPlayer] E-2斬撃エフェクトのPrefabが未設定です。通常斬撃へフォールバックします。",
                        this);
                }
                instance.transform.localScale = ScaleFor(worldScale, parentScale);
                instance.Play();
                EffectPlayed?.Invoke(hit, instance);
                return;
            }

            EnhancedSlashEffect enhanced = TakeEnhancedInstance();
            enhanced.transform.SetPositionAndRotation(swing.RootPosition, rotation);
            enhanced.transform.localScale = ScaleFor(worldScale, parentScale);
            enhanced.Play();
            EnhancedEffectPlayed?.Invoke(hit, enhanced);
            return;
        }

        instance.transform.localScale = ScaleFor(worldScale, parentScale);
        instance.Play();
        EffectPlayed?.Invoke(hit, instance);
    }

    /// <summary>命中した標的へE-2を配置した直後に通知する。</summary>
    public event Action<SwordHit, EnhancedSlashEffect> EnhancedEffectPlayed;

    /// <summary>モジュール側の演出に置き換えたため、斬撃エフェクトを出さなかった命中を通知する。</summary>
    public event Action<SwordHit> EffectReplaced;

    private bool ReplacedByModule(IDamageable target)
    {
        if (_swordWeapon == null || _swordWeapon.Modules == null)
            return false;

        for (int i = 0; i < _swordWeapon.Modules.Count; i++)
        {
            if (_swordWeapon.Modules[i] is ISlashEffectReplacer replacer
                && replacer.ReplacesSlashEffect(target))
                return true;
        }

        return false;
    }

    /// <summary>親（船側）の子にして、船が進んでも弧が取り残されないようにする。</summary>
    private void EnsureInstancesParented()
    {
        if (_instances == null)
            return;

        Transform reference = _swingDetector != null ? _swingDetector.MotionReference : null;
        if (reference == null || _instancesParent == reference)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            if (_instances[i] != null)
                _instances[i].transform.SetParent(reference, true);
        }
        if (_enhancedInstances != null)
        {
            for (int i = 0; i < _enhancedInstances.Length; i++)
            {
                if (_enhancedInstances[i] != null)
                    _enhancedInstances[i].transform.SetParent(reference, true);
            }
        }
        _instancesParent = reference;
    }

    private bool UsesEnhancedSlash()
    {
        if (_swordWeapon == null || _swordWeapon.Modules == null)
            return false;

        for (int i = 0; i < _swordWeapon.Modules.Count; i++)
        {
            if (_swordWeapon.Modules[i] is IEnhancedSlashSource source
                && source.UsesEnhancedSlash)
                return true;
        }
        return false;
    }

    private static Vector3 ScaleFor(float worldScale, Vector3 parentScale)
    {
        return new Vector3(
            worldScale / SafeScale(parentScale.x),
            worldScale / SafeScale(parentScale.y),
            worldScale / SafeScale(parentScale.z));
    }

    private static float SafeScale(float value)
    {
        return Mathf.Abs(value) < 0.0001f ? 1f : value;
    }

    private NormalSlashEffect TakeInstance()
    {
        if (_nextIndex >= _instances.Length)
            _nextIndex = 0;

        NormalSlashEffect instance = _instances[_nextIndex];
        _nextIndex = (_nextIndex + 1) % _instances.Length;
        return instance;
    }

    private EnhancedSlashEffect TakeEnhancedInstance()
    {
        if (_nextEnhancedIndex >= _enhancedInstances.Length)
            _nextEnhancedIndex = 0;

        EnhancedSlashEffect instance = _enhancedInstances[_nextEnhancedIndex];
        _nextEnhancedIndex = (_nextEnhancedIndex + 1) % _enhancedInstances.Length;
        return instance;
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
        if (_enhancedInstances == null)
            return;

        for (int i = 0; i < _enhancedInstances.Length; i++)
        {
            if (_enhancedInstances[i] != null)
                _enhancedInstances[i].Stop();
        }
    }
}
