using UnityEngine;

public sealed class LaserModuleGameplayTarget : MonoBehaviour, IDamageable
{
    [SerializeField]
    private int _index;

    [SerializeField]
    private float _maxHp = 100f;

    [SerializeField]
    private Renderer _body;

    [SerializeField]
    private TextMesh _statusText;

    private MaterialPropertyBlock _properties;
    private float _hp;
    private int _hitCount;

    public int Index => _index;
    public int HitCount => _hitCount;
    public float Hp => _hp;
    public float MaxHp => _maxHp;
    public bool BuildsCombo => false;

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

        _hp = Mathf.Max(0f, _hp - info.Amount);
        _hitCount++;
        RefreshDisplay();
        Debug.Log(
            $"[LaserGameplayTest] Target {_index} hit={_hitCount} hp={_hp:0.##} damage={info.Amount:0.##}",
            this
        );
    }

    public void ResetTarget()
    {
        _hp = _maxHp;
        _hitCount = 0;
        RefreshDisplay();
    }

    public string Snapshot()
    {
        return $"T{_index}: hits={_hitCount}, hp={_hp:0.##}/{_maxHp:0.##}";
    }

    private void RefreshDisplay()
    {
        float remaining = _maxHp > 0f ? _hp / _maxHp : 0f;
        Color color = Color.Lerp(new Color(0.95f, 0.15f, 0.08f), new Color(0.1f, 0.8f, 0.3f), remaining);

        if (_body != null)
        {
            _properties ??= new MaterialPropertyBlock();
            _body.GetPropertyBlock(_properties);
            _properties.SetColor("_BaseColor", color);
            _properties.SetColor("_Color", color);
            _body.SetPropertyBlock(_properties);
        }

        if (_statusText != null)
        {
            _statusText.text = $"TARGET {_index}\nHP {_hp:0}/{_maxHp:0}\nHITS {_hitCount}";
        }
    }
}
