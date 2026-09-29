using UnityEngine;

/// <summary>
/// Chain Lightning (#169) の被弾・被雷観測ターゲット。
/// 本番の IDamageable / IStatusReceiver 経路でダメージと Shocked を受け取り、ヒット数と残り時間を記録する。
/// 複数 Collider はこのルートに重ねて置き、GunWeapon / 伝播処理の重複除外を観測する。
/// </summary>
public sealed class ChainLightningGameplayTarget : MonoBehaviour, IDamageable, IStatusReceiver
{
    [SerializeField]
    private int _index;

    [SerializeField]
    private float _maxHp = 1000f;

    [SerializeField]
    private Renderer _body;

    [SerializeField]
    private TextMesh _statusText;

    private MaterialPropertyBlock _properties;
    private float _hp;
    private int _hitCount;
    private int _frameHits;
    private int _lastHitFrame = -1;
    private int _shockedCount;
    private float _shockedDuration;
    private float _shockedUntil;
    private int _frameShocked;
    private int _lastShockedFrame = -1;

    public int Index => _index;
    public int HitCount => _hitCount;
    public float Hp => _hp;
    public float MaxHp => _maxHp;
    public bool BuildsCombo => true;
    public bool IsShocked => Time.time < _shockedUntil;

    private void Awake()
    {
        ResetTarget();
    }

    private void Update()
    {
        // 同一フレーム内のヒット/Shocked 数を集計し、フレームが替わったらリセットする。
        if (Time.frameCount != _lastHitFrame)
        {
            _frameHits = 0;
            _lastHitFrame = Time.frameCount;
        }

        if (Time.frameCount != _lastShockedFrame)
        {
            _frameShocked = 0;
            _lastShockedFrame = Time.frameCount;
        }

        RefreshDisplay();
    }

    public void TakeDamage(in DamageInfo info)
    {
        if (_hp <= 0f)
        {
            return;
        }

        _hp = Mathf.Max(0f, _hp - info.Amount);
        _hitCount++;
        _frameHits++;
        _lastHitFrame = Time.frameCount;
        RefreshDisplay();
        Debug.Log(
            $"[ChainGameplay] Target {_index} hit={_hitCount} frameHits={_frameHits} hp={_hp:0.##} damage={info.Amount:0.##}",
            this
        );
    }

    public void ApplyStatus(in StatusInfo info)
    {
        if (info.Kind != StatusKind.Shocked)
        {
            Debug.Log(
                $"[ChainGameplay] Target {_index} status={info.Kind} amount={info.AmountPerSecond:0.##}/s duration={info.Duration:0.##}",
                this
            );
            return;
        }

        _shockedCount++;
        _frameShocked++;
        _lastShockedFrame = Time.frameCount;
        _shockedDuration = info.Duration;
        _shockedUntil = Time.time + info.Duration;
        RefreshDisplay();
        Debug.Log(
            $"[ChainGameplay] Target {_index} Shocked count={_shockedCount} duration={info.Duration:0.##} frameShocked={_frameShocked}",
            this
        );
    }

    public void ResetTarget()
    {
        _hp = _maxHp;
        _hitCount = 0;
        _frameHits = 0;
        _lastHitFrame = -1;
        _shockedCount = 0;
        _shockedDuration = 0f;
        _shockedUntil = 0f;
        _frameShocked = 0;
        _lastShockedFrame = -1;
        RefreshDisplay();
    }

    public string Snapshot()
    {
        string shocked;
        if (IsShocked)
        {
            float remaining = Mathf.Max(0f, _shockedUntil - Time.time);
            shocked = $"shocked={remaining:0.##}/{_shockedDuration:0.##}s({_shockedCount})";
        }
        else
        {
            shocked = $"shocked=off({_shockedCount})";
        }

        return $"T{_index}: hits={_hitCount} frameHits={_frameHits} hp={_hp:0}/{_maxHp:0} {shocked}";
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
            string shock = IsShocked ? $"{Mathf.Max(0f, _shockedUntil - Time.time):0.0}s" : "-";
            _statusText.text = $"TARGET {_index}\nHP {_hp:0}/{_maxHp:0}\nHITS {_hitCount}\nSHOCK {shock}";
        }
    }
}
