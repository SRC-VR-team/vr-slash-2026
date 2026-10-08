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

    /// <summary>
    /// InStage 以外で被弾させないための参照（#55）。同じ GameSystem.prefab 内なのでドラッグでよい。
    /// 未設定でも落ちない（Sandbox で GameSystem 単体を置いたときのため）。WaveSystem と同じ形。
    /// </summary>
    [SerializeField]
    private PhaseManager _phaseManager;

    public static event Action<float, float> OnHpChanged;

    public static event Action OnPlayerDead;

    /// <summary>実際に HP が減ったときだけ発火する。無敵時間で無効化された攻撃では飛ばない。</summary>
    public static event Action<float> OnDamageApplied;

    private float _lastDamagedAt = float.NegativeInfinity;
    private bool _dead;

    public float Hp { get; private set; }

    public float MaxHp => _maxHp;

    /// <summary>
    /// 被弾。<b>InStage 以外・無敵時間中は何も起きない</b>（イベントも飛ばない）。
    /// HP が減らないときに疑うのはこの3つのガード（死亡済み / フェーズ / 無敵時間）。
    /// </summary>
    public void ApplyDamage(float amount)
    {
        if (_dead || amount <= 0f)
        {
            return;
        }

        // InStage 以外では被弾しない（#55）。イベント購読ではなく「そのとき読む」形にしているのは、
        // OnPhaseChanged は変化しか伝えず、Play 開始直後（Title）に一度も飛ばないため。
        if (_phaseManager != null && _phaseManager.Phase != GamePhase.InStage)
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

    /// <summary>ステージ開始時／（将来）コンティニュー時。HP は回復しない。</summary>
    public void ResetStage()
    {
        _dead = false;
        _lastDamagedAt = float.NegativeInfinity;
        OnHpChanged?.Invoke(Hp, _maxHp);
    }

    /// <summary>Title に戻るとき。ResetSession は必ず ResetStage を内側に含む。</summary>
    public void ResetSession()
    {
        Hp = _maxHp;
        ResetStage();
    }

#if UNITY_EDITOR
    /// <summary>
    /// Sandboxの手動確認専用。被弾APIの無敵時間・フェーズ・死亡状態に左右されず、
    /// 現在HPを決定的に変更する。本番ゲームの処理からは使用しない。
    /// </summary>
    public void SetHpForSandbox(float hp)
    {
        if (float.IsNaN(hp) || float.IsInfinity(hp))
            return;

        _dead = false;
        _lastDamagedAt = float.NegativeInfinity;
        Hp = Mathf.Clamp(hp, 0f, _maxHp);
        OnHpChanged?.Invoke(Hp, _maxHp);
    }
#endif

    private void Awake()
    {
        Hp = _maxHp;

        if (_phaseManager == null)
        {
            _phaseManager =
                GetComponentInParent<GameManager>() != null
                    ? GetComponentInParent<GameManager>().GetComponentInChildren<PhaseManager>(true)
                    : null;
        }
    }
}
