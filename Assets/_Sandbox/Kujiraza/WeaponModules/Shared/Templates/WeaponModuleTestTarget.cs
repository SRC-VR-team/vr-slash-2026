using UnityEngine;
using System.Collections.Generic;

/// <summary>武器モジュールを実際の IDamageable 経路で確認する Sandbox 専用ターゲット。</summary>
public sealed class WeaponModuleTestTarget : MonoBehaviour, IDamageable
{
    [SerializeField] private string _targetName = "Target";
    [SerializeField, Min(0f)] private float _maxHp = 100f;
    [SerializeField] private bool _buildsCombo;
    [SerializeField] private Renderer _renderer;
    [SerializeField] private TextMesh _statusText;

    private MaterialPropertyBlock _properties;
    private float _hp;
    private int _hitCount;
    private DamageInfo _lastDamage;
    private bool _hasLastDamage;
    private readonly List<Vector3> _hitPoints = new List<Vector3>();

    public float Hp => _hp;
    public float MaxHp => _maxHp;
    public int HitCount => _hitCount;
    public DamageInfo LastDamage => _lastDamage;
    public bool HasLastDamage => _hasLastDamage;
    public bool BuildsCombo => _buildsCombo;
    public IReadOnlyList<Vector3> HitPoints => _hitPoints;

    private void Awake()
    {
        ResetTarget();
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

    public void ResetTarget()
    {
        _hp = Mathf.Max(0f, _maxHp);
        _hitCount = 0;
        _lastDamage = default;
        _hasLastDamage = false;
        _hitPoints.Clear();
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
        return $"phase={phase} target={_targetName} active={gameObject.activeSelf} hp={_hp:0.##}/{_maxHp:0.##} hits={_hitCount} last={damage}";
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
            _statusText.text = $"{_targetName}\nHP {_hp:0.##}/{_maxHp:0.##}\nHITS {_hitCount}";
        }
    }
}
