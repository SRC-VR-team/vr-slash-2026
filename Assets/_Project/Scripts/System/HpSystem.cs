using System;
using UnityEngine;

/// <summary>
/// HP の実体。<b>HP を持つのはここだけ</b>で、PlayerRig 側に HP 変数を作らない（二重管理はバグの温床）。
/// 無敵時間の判断もここが持つ。だからコンボ破棄（#58）は OnDamageApplied を見る。
/// </summary>
public sealed class HpSystem : MonoBehaviour, IGameStateResettable
{
    [SerializeField]
    private float _maxHp = 100f;

    /// <summary>被弾後の無敵時間（秒）。</summary>
    [SerializeField]
    private float _invincibleSeconds = 0.5f;

    public static event Action<float, float> OnHpChanged;

    public static event Action OnPlayerDead;

    /// <summary>実際に HP が減ったときだけ発火する。無敵時間で無効化された攻撃では飛ばない。</summary>
    public static event Action<float> OnDamageApplied;

    private float _lastDamagedAt = float.NegativeInfinity;
    private bool _dead;

    public float Hp { get; private set; }

    public float MaxHp => _maxHp;

    /// <summary>被弾。無敵時間中なら何も起きない（イベントも飛ばない）。</summary>
    public void ApplyDamage(float amount)
    {
        if (_dead || amount <= 0f)
        {
            return;
        }

        if (Time.time - _lastDamagedAt < _invincibleSeconds)
        {
            return;
        }

        _lastDamagedAt = Time.time;
        Hp = Mathf.Max(0f, Hp - amount);

        OnDamageApplied?.Invoke(amount);
        OnHpChanged?.Invoke(Hp, _maxHp);

        if (Hp <= 0f)
        {
            _dead = true;
            OnPlayerDead?.Invoke();
        }
    }

    /// <summary>ドレインモジュールからの回復（#51）。</summary>
    public void Heal(float amount)
    {
        if (_dead || amount <= 0f)
        {
            return;
        }

        Hp = Mathf.Min(_maxHp, Hp + amount);
        OnHpChanged?.Invoke(Hp, _maxHp);
    }

    /// <summary>ステージ開始時／（将来）コンティニュー時。HP は全回復する。</summary>
    public void ResetStage()
    {
        _dead = false;
        _lastDamagedAt = float.NegativeInfinity;
        Hp = _maxHp;
        OnHpChanged?.Invoke(Hp, _maxHp);
    }

    /// <summary>Title に戻るとき。ResetSession は必ず ResetStage を内側に含む。</summary>
    public void ResetSession()
    {
        ResetStage();
    }

    private void Awake()
    {
        Hp = _maxHp;
    }
}
