using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 武器モジュールを実際の IDamageable / IStatusReceiver 経路で確認する Sandbox 専用ターゲット。
/// 障害物フラグが立っていない標的は敵として状態異常を受け、継続ダメージ（DoT）を EnemyHealth と同じ仕様で処理する。
/// 障害物は状態異常を一切受けない。コンボ対象かどうか（BuildsCombo）は検証ごとに切り替えるため独立して持つ。
/// </summary>
public sealed class WeaponModuleTestTarget : MonoBehaviour, IDamageable, IStatusReceiver, IStatusAcceptor
{
    /// <summary>敵標的へ DoT が付与・再付与された（標的、命中点、法線）。E-6 などの演出側が購読する。</summary>
    public static event Action<WeaponModuleTestTarget, Vector3, Vector3> DamageOverTimeApplied;

    [SerializeField] private string _targetName = "Target";
    [SerializeField, Min(0f)] private float _maxHp = 100f;
    [SerializeField] private bool _buildsCombo;
    [Tooltip("障害物として扱う。状態異常（DoT・Shocked）を受け付けない")]
    [SerializeField] private bool _isObstacle;
    [SerializeField] private Renderer _renderer;
    [SerializeField] private TextMesh _statusText;

    private MaterialPropertyBlock _properties;
    private float _hp;
    private int _hitCount;
    private DamageInfo _lastDamage;
    private bool _hasLastDamage;
    private readonly List<Vector3> _hitPoints = new List<Vector3>();

    // DoT。Tick は武器の命中ではないので HitCount / HitPoints には数えない（区間ごとの命中表を崩さない）。
    private bool _dotActive;
    private float _dotUntil;
    private float _dotNextTick;
    private float _dotDamagePerTick;
    private float _dotInterval;
    private int _dotApplyCount;
    private int _dotTickCount;
    private float _dotDamageTotal;

    public float Hp => _hp;
    public float MaxHp => _maxHp;
    public int HitCount => _hitCount;
    public DamageInfo LastDamage => _lastDamage;
    public bool HasLastDamage => _hasLastDamage;
    public bool BuildsCombo => _buildsCombo;
    public bool IsObstacle => _isObstacle;
    public IReadOnlyList<Vector3> HitPoints => _hitPoints;
    public bool IsDamageOverTimeActive => _dotActive;
    public float DamageOverTimeRemaining => _dotActive ? Mathf.Max(0f, _dotUntil - Time.time) : 0f;
    public int DamageOverTimeApplyCount => _dotApplyCount;
    public int DamageOverTimeTickCount => _dotTickCount;
    public float DamageOverTimeDamage => _dotDamageTotal;

    private void Awake()
    {
        ResetTarget();
    }

    private void OnDisable()
    {
        ResetDamageOverTime();
    }

    private void Update()
    {
        if (!_dotActive)
        {
            return;
        }

        float now = Time.time;
        const float boundaryEpsilon = 0.0001f;
        while (_dotActive && _hp > 0f && now >= _dotNextTick && _dotNextTick <= _dotUntil + boundaryEpsilon)
        {
            _hp = Mathf.Max(0f, _hp - _dotDamagePerTick);
            _dotTickCount++;
            _dotDamageTotal += _dotDamagePerTick;

            // EnemyHealth と同じく、実際に入った Tick だけをコンボに数える。
            if (_buildsCombo)
            {
                GameManager.Instance?.ReportHitLanded(DamageType.Sword);
            }

            _dotNextTick += _dotInterval;
        }

        if (_hp <= 0f || now >= _dotUntil + boundaryEpsilon)
        {
            _dotActive = false;
        }

        RefreshDisplay();
    }

    public void TakeDamage(in DamageInfo info)
    {
        if (_hp <= 0f)
        {
            return;
        }

        _lastDamage = info;
        _hasLastDamage = true;
        _hitCount++;
        _hitPoints.Add(info.Point);
        _hp = Mathf.Max(0f, _hp - info.Amount);
        RefreshDisplay();
    }

    public bool CanReceiveStatus(StatusKind kind)
    {
        return !_isObstacle && isActiveAndEnabled && _hp > 0f;
    }

    public void ApplyStatus(in StatusInfo info)
    {
        if (!CanReceiveStatus(info.Kind))
        {
            return;
        }

        // Shocked など DoT 以外は受け取るだけで、標的側の挙動は変えない。
        if (info.Kind == StatusKind.DamageOverTime)
        {
            ApplyDamageOverTime(info);
        }
    }

    public void ResetTarget()
    {
        _hp = Mathf.Max(0f, _maxHp);
        _hitCount = 0;
        _lastDamage = default;
        _hasLastDamage = false;
        _hitPoints.Clear();
        ResetDamageOverTime();
        RefreshDisplay();
    }

    public string Snapshot()
    {
        string phase = GameManager.Instance != null
            ? GameManager.Instance.Phase.ToString()
            : "NoGameManager";
        string damage = _hasLastDamage
            ? $"{_lastDamage.Amount:0.##}/{_lastDamage.Type}@{_lastDamage.Point:F2}"
            : "none";
        string kind = _isObstacle ? "obstacle" : "enemy";
        return $"phase={phase} target={_targetName} kind={kind} active={gameObject.activeSelf} hp={_hp:0.##}/{_maxHp:0.##} hits={_hitCount} last={damage} " +
               $"dot={(_dotActive ? DamageOverTimeRemaining.ToString("0.##") + "s" : "off")} dotApplies={_dotApplyCount} dotTicks={_dotTickCount} dotDamage={_dotDamageTotal:0.##}";
    }

    private void ApplyDamageOverTime(in StatusInfo info)
    {
        float damagePerTick = info.AmountPerSecond * info.TickInterval;
        if (!IsPositive(info.TickInterval) || !IsPositive(info.Duration) || !IsPositive(damagePerTick))
        {
            return;
        }

        float now = Time.time;
        bool wasActive = _dotActive;
        _dotActive = true;
        _dotUntil = now + info.Duration;
        _dotDamagePerTick = damagePerTick;
        _dotInterval = info.TickInterval;
        _dotApplyCount++;

        // EnemyHealth と同じく、再付与では周期をリセットせず現在の Tick 予定を維持する。
        if (!wasActive)
        {
            _dotNextTick = now + _dotInterval;
        }

        Vector3 point = _hasLastDamage ? _lastDamage.Point : transform.position;
        Vector3 normal = _hasLastDamage && _lastDamage.Normal.sqrMagnitude > 0.000001f
            ? _lastDamage.Normal.normalized
            : Vector3.up;
        RefreshDisplay();
        DamageOverTimeApplied?.Invoke(this, point, normal);
    }

    private void ResetDamageOverTime()
    {
        _dotActive = false;
        _dotUntil = 0f;
        _dotNextTick = 0f;
        _dotDamagePerTick = 0f;
        _dotInterval = 0f;
        _dotApplyCount = 0;
        _dotTickCount = 0;
        _dotDamageTotal = 0f;
    }

    private static bool IsPositive(float value)
    {
        return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private void RefreshDisplay()
    {
        float ratio = _maxHp > 0f ? _hp / _maxHp : 0f;
        if (_renderer != null)
        {
            _properties ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_properties);
            Color color = Color.Lerp(Color.red, Color.green, ratio);
            _properties.SetColor("_BaseColor", color);
            _properties.SetColor("_Color", color);
            _renderer.SetPropertyBlock(_properties);
        }

        if (_statusText != null)
        {
            string dot = _dotActive ? $"\nDOT {DamageOverTimeRemaining:0.0}s" : string.Empty;
            string obstacle = _isObstacle ? " [OBSTACLE]" : string.Empty;
            _statusText.text = $"{_targetName}{obstacle}\nHP {_hp:0.##}/{_maxHp:0.##}\nHITS {_hitCount}{dot}";
        }
    }
}
