using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// E-11 ホーミングレーザーの確認用。銃の代わりに発射点から毎秒一定数の仮の弾を撃ち、
/// ゲーム側と同じく「弾1発につき HomingLaserEffect を1つ Play(弾) し、消えたら Release」する。
/// 見た目確認専用で、判定・ダメージは持たない。
/// </summary>
public sealed class HomingLaserPreviewController : MonoBehaviour
{
    [SerializeField] private HomingLaserEffect _effectPrefab;
    [SerializeField] private Transform _emitter;
    [SerializeField] private Transform[] _targets;
    [SerializeField, Min(0.1f)] private float _shotsPerSecond = 10f;
    [SerializeField, Min(0f)] private float _speed = 15f;
    [SerializeField, Min(0f)] private float _turnSpeed = 540f;
    [SerializeField, Min(0.01f)] private float _lifetime = 3f;
    [SerializeField, Range(0f, 90f)] private float _spreadAngle = 70f;
    [SerializeField, Min(0f)] private float _targetOrbitRadius = 0.6f;
    [SerializeField] private int _seed = 11;
    [SerializeField] private bool _firing = true;

    sealed class Shot
    {
        public Transform Body;
        public HomingLaserEffect Effect;
        public Transform Target;
        public Vector3 Direction;
        public float Elapsed;
    }

    readonly List<Shot> _active = new List<Shot>();
    readonly List<Transform> _freeBodies = new List<Transform>();
    readonly List<HomingLaserEffect> _effects = new List<HomingLaserEffect>();
    System.Random _random;
    float _fireAccumulator;
    int _shotIndex;
    Vector3[] _targetOrigins;

    public int ActiveShotCount => _active.Count;
    public int EffectInstanceCount => _effects.Count;

    public bool Firing
    {
        get => _firing;
        set => _firing = value;
    }

    void Awake()
    {
        _random = new System.Random(_seed);
        _targetOrigins = new Vector3[_targets != null ? _targets.Length : 0];
        for (int i = 0; i < _targetOrigins.Length; i++)
            _targetOrigins[i] = _targets[i] != null ? _targets[i].position : Vector3.zero;
    }

    void OnDisable()
    {
        foreach (Shot shot in _active)
        {
            if (shot.Effect != null)
                shot.Effect.Stop();
            if (shot.Body != null)
                _freeBodies.Add(shot.Body);
        }
        _active.Clear();
    }

    void OnDestroy()
    {
        foreach (HomingLaserEffect effect in _effects)
            if (effect != null)
                Destroy(effect.gameObject);
        foreach (Transform body in _freeBodies)
            if (body != null)
                Destroy(body.gameObject);
        _effects.Clear();
        _freeBodies.Clear();
    }

    void Update()
    {
        float deltaTime = Time.deltaTime;
        MoveTargets();

        if (_firing && _emitter != null && _effectPrefab != null)
        {
            _fireAccumulator += deltaTime * _shotsPerSecond;
            while (_fireAccumulator >= 1f)
            {
                _fireAccumulator -= 1f;
                Fire();
            }
        }

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            Shot shot = _active[i];
            if (!StepShot(shot, deltaTime))
                FinishShot(i);
        }
    }

    void MoveTargets()
    {
        if (_targets == null)
            return;

        float time = Time.time;
        for (int i = 0; i < _targets.Length; i++)
        {
            if (_targets[i] == null)
                continue;
            float phase = time * (0.7f + 0.23f * i) + i * 2.1f;
            _targets[i].position = _targetOrigins[i]
                + new Vector3(Mathf.Cos(phase), Mathf.Sin(phase * 1.3f) * 0.5f, 0f) * _targetOrbitRadius;
        }
    }

    void Fire()
    {
        Transform target = PickTarget();
        Vector3 forward = _emitter.forward;
        Vector3 right = _emitter.right;
        Vector3 up = _emitter.up;

        // 銃身から外へ散らしてから曲がって向かう軌跡を作る（多方向から飛ぶ見た目の確認用）。
        float angle = (float)_random.NextDouble() * Mathf.PI * 2f;
        float spread = Mathf.Lerp(0.5f, 1f, (float)_random.NextDouble()) * _spreadAngle;
        Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
        Vector3 direction = Quaternion.AngleAxis(spread, Vector3.Cross(forward, radial)) * forward;

        Transform body = RentBody();
        body.SetPositionAndRotation(_emitter.position, Quaternion.LookRotation(direction));
        body.gameObject.SetActive(true);

        HomingLaserEffect effect = RentEffect();
        effect.transform.position = body.position;
        effect.Play(body);

        _active.Add(new Shot
        {
            Body = body,
            Effect = effect,
            Target = target,
            Direction = direction.normalized,
            Elapsed = 0f,
        });
        _shotIndex++;
    }

    Transform PickTarget()
    {
        if (_targets == null || _targets.Length == 0)
            return null;
        return _targets[_shotIndex % _targets.Length];
    }

    bool StepShot(Shot shot, float deltaTime)
    {
        if (shot.Body == null)
            return false;

        if (shot.Target != null)
        {
            Vector3 toTarget = shot.Target.position - shot.Body.position;
            if (toTarget.magnitude <= _speed * deltaTime + 0.05f)
            {
                shot.Body.position = shot.Target.position;
                return false;
            }
            shot.Direction = Vector3.RotateTowards(
                shot.Direction, toTarget.normalized, _turnSpeed * Mathf.Deg2Rad * deltaTime, 0f).normalized;
        }

        shot.Body.position += shot.Direction * (_speed * deltaTime);
        shot.Elapsed += deltaTime;
        return shot.Elapsed < _lifetime;
    }

    void FinishShot(int index)
    {
        Shot shot = _active[index];
        _active.RemoveAt(index);
        // ゲーム側と同じく、弾を片付ける前に Release して尾を自然に消す。
        if (shot.Effect != null)
            shot.Effect.Release();
        if (shot.Body != null)
        {
            shot.Body.gameObject.SetActive(false);
            _freeBodies.Add(shot.Body);
        }
    }

    Transform RentBody()
    {
        int last = _freeBodies.Count - 1;
        if (last >= 0)
        {
            Transform body = _freeBodies[last];
            _freeBodies.RemoveAt(last);
            if (body != null)
                return body;
        }

        var created = new GameObject("Preview Homing Shot");
        created.transform.SetParent(transform, false);
        return created.transform;
    }

    HomingLaserEffect RentEffect()
    {
        foreach (HomingLaserEffect candidate in _effects)
        {
            if (candidate != null && !candidate.IsPlaying)
                return candidate;
        }

        HomingLaserEffect created = Instantiate(_effectPrefab, transform);
        created.name = $"HomingLaserEffect ({_effects.Count})";
        _effects.Add(created);
        return created;
    }
}
