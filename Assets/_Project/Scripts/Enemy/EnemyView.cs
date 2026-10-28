using UnityEngine;

/// <summary>
/// 敵の見た目（#45）。<b>言われたものを出すだけ</b>で、判断も判定もしない。
///
/// 攻撃の絵は Animator が持つ（AttackReady → Attack）。
/// このクラスはパラメータを渡すだけで、予兆が何秒かも、いつ当たるかも知らない。
///
/// Animator のパラメータ（コントローラー側にこの名前で作る）
///   Attack  (Trigger) … 攻撃開始。予兆 → 攻撃を Animator が続けて再生する
///   Dead    (Trigger) … 死亡。Any State → Death
///   Chasing (Bool)    … 追いかけている間 true（Idle ⇔ Chase の切り替え）
///   Flinch  (Trigger) … 被弾ののけぞり。死亡後以外は送る（攻撃中は攻撃を打ち切る）
/// ★コントローラーに無いパラメータは送らない（古いコントローラーでも警告を出さない）。
///
/// ★状態ごとの色は M1 のグレーボックス用。本番モデルでは _tintByState をオフにする。
/// </summary>
public sealed class EnemyView : MonoBehaviour
{
    [Header("再生する Animator。未設定なら子（モデル側）→ 親の順で探す")]
    [SerializeField]
    private Animator _animator;

    [Header("被弾ののけぞり")]
    [Tooltip(
        "被弾で Flinch を送る（死亡後は送らない）。攻撃中にのけぞると、その攻撃は打ち切られる"
    )]
    [SerializeField]
    private bool _flinchOnHit = true;

    [Tooltip("のけぞりを続けて送らない秒数。連射でのけぞりっぱなしにならないように")]
    [SerializeField, Min(0f)]
    private float _flinchCooldown = 0.6f;

    [Header("攻撃中は黄・死亡は灰に塗る（M1 のグレーボックス用。本番モデルではオフ）")]
    [SerializeField]
    private bool _tintByState = true;

    [Header("色を変える対象。未設定なら子から探す")]
    [SerializeField]
    private Renderer _renderer;

    [Header("攻撃中・死亡の色（M1 のグレーボックス用）")]
    [SerializeField]
    private Color _attackColor = new Color(1f, 0.82f, 0.15f); // 黄

    [SerializeField]
    private Color _deadColor = new Color(0.28f, 0.28f, 0.3f); // 灰

    [Header("被弾した瞬間のフラッシュ")]
    [SerializeField]
    private Color _hitColor = new Color(1f, 0.15f, 0.1f); // 赤

    [Tooltip("光っている時間（秒）。長いと連射で光りっぱなしになる")]
    [SerializeField]
    private float _hitSeconds = 0.08f;

    /// <summary>被弾フラッシュの残り秒。0 以下なら光っていない。</summary>
    private float _hitLeft;

    /// <summary>いまの状態。フラッシュが消えたときに戻る色を決めるために覚えておく。</summary>
    private EnemyBrain.EnemyState _state = EnemyBrain.EnemyState.Idle;

    // ★Animator のパラメータ名は文字列で毎回渡すとタイプミスに気づけないので ID にしておく。
    //   名前は EnemyGrunt.controller の Parameters と完全に一致していること。
    private static readonly int AttackTriggerId = Animator.StringToHash("Attack");
    private static readonly int DeadTriggerId = Animator.StringToHash("Dead");
    private static readonly int ChasingBoolId = Animator.StringToHash("Chasing");
    private static readonly int FlinchTriggerId = Animator.StringToHash("Flinch");

    /// <summary>コントローラーにあるパラメータ。無いものは送らない。</summary>
    private readonly System.Collections.Generic.HashSet<int> _parameters =
        new System.Collections.Generic.HashSet<int>();

    private float _lastFlinchAt = float.NegativeInfinity;

    /// <summary>
    /// のけぞりを送った。★見た目はこのクラスが出すが、攻撃の打ち切りは EnemyAttack が判断する。
    /// </summary>
    public event System.Action Flinched;

    // ★マテリアルそのものを書き換えると（_renderer.material）、敵1体ごとに
    //   マテリアルの複製が作られて増えていく。MaterialPropertyBlock なら複製されない。
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color"); // Built-in

    private MaterialPropertyBlock _block;

    /// <summary>攻撃していないときの色。Prefab のマテリアルから起動時に取る。</summary>
    private Color _defaultColor = Color.white;

    private void Awake()
    {
        // ★本番モデルでは Animator が子（FBX のルート）にある。グレーボックスでは自分（親）にある。
        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>(true);
        }

        if (_animator == null)
        {
            _animator = GetComponentInParent<Animator>();
        }

        if (_animator != null)
        {
            foreach (AnimatorControllerParameter p in _animator.parameters)
            {
                _parameters.Add(p.nameHash);
            }
        }

        if (_renderer == null)
        {
            _renderer = GetComponentInChildren<Renderer>();
        }

        _block = new MaterialPropertyBlock();

        Material source = _renderer != null ? _renderer.sharedMaterial : null;
        if (source != null)
        {
            if (source.HasProperty(BaseColorId))
            {
                _defaultColor = source.GetColor(BaseColorId);
            }
            else if (source.HasProperty(ColorId))
            {
                _defaultColor = source.GetColor(ColorId);
            }
        }
    }

    /// <summary>状態が変わったときに呼ばれる。</summary>
    public void SetState(EnemyBrain.EnemyState state)
    {
        _state = state;

        // 被弾フラッシュ中は上書きしない。消えるときに状態の色へ戻る。
        if (_hitLeft <= 0f)
        {
            Apply(ColorFor(state));
        }

        // Idle ⇔ Chase の切り替え。攻撃から戻ったときも、ここで Chase に戻る。
        if (_animator != null && _parameters.Contains(ChasingBoolId))
        {
            _animator.SetBool(ChasingBoolId, state == EnemyBrain.EnemyState.Chase);
        }

        if (state == EnemyBrain.EnemyState.Dead)
        {
            PlayDead();
        }
    }

    /// <summary>
    /// 死亡時に攻撃モーションを打ち切る（Any State → Dead）。
    ///
    /// ★攻撃の途中で死ぬと、Animator は予兆 → 攻撃を最後まで再生し、Model が約 2m を
    ///   一瞬で突進する（Attack.anim）。EnemyAttack.CancelAttack でダメージは止まるが、
    ///   見た目の突進は Animator を止めないと残る。向きも固まっているので、船が進んだ後の
    ///   プレイヤーの横や後ろへ飛び出して見える。
    /// ★Dead.anim は空で Write Defaults が有効なので、遷移の間に Model は元の位置へ戻る。
    /// </summary>
    private void PlayDead()
    {
        if (_animator == null)
        {
            return;
        }

        // 予約済みの攻撃が Dead の後に拾われないよう、先に取り消す。
        if (_parameters.Contains(AttackTriggerId))
        {
            _animator.ResetTrigger(AttackTriggerId);
        }

        if (_parameters.Contains(FlinchTriggerId))
        {
            _animator.ResetTrigger(FlinchTriggerId);
        }

        if (_parameters.Contains(DeadTriggerId))
        {
            _animator.SetTrigger(DeadTriggerId);
        }
    }

    /// <summary>
    /// 被弾した瞬間に一瞬赤く光る（#38 #39 の当たった手応え）。
    ///
    /// ★実機では「撃てているのか」がまったく分からない。銃には発砲音も銃口の光も弾道も無く、
    ///   Debug.DrawRay は Scene ビュー専用で表示されない。
    ///   当たった側が光るだけで「命中した」が伝わるので、最も安い手応えとしてここに置く。
    /// </summary>
    public void PlayHit()
    {
        _hitLeft = _hitSeconds;
        Apply(_hitColor);
        TryFlinch();
    }

    /// <summary>
    /// 被弾ののけぞり。死亡後は送らない（Death を上書きしてしまう）。
    /// ★攻撃中に送ると予兆・攻撃のクリップが途中で切れ、OnAttackEnd が来なくなる。
    ///   そのため Flinched で知らせ、EnemyAttack にその攻撃を打ち切らせる。
    /// </summary>
    private void TryFlinch()
    {
        if (!_flinchOnHit || _animator == null || !_parameters.Contains(FlinchTriggerId))
        {
            return;
        }

        if (_state == EnemyBrain.EnemyState.Dead)
        {
            return;
        }

        if (Time.time - _lastFlinchAt < _flinchCooldown)
        {
            return;
        }

        _lastFlinchAt = Time.time;

        // 予約済みの攻撃がのけぞりの後に拾われないよう、先に取り消す。
        if (_parameters.Contains(AttackTriggerId))
        {
            _animator.ResetTrigger(AttackTriggerId);
        }

        _animator.SetTrigger(FlinchTriggerId);
        Flinched?.Invoke();
    }

    private void Update()
    {
        // ★光っている間だけ動く。出ていないときは1行目で抜ける。
        if (_hitLeft <= 0f)
        {
            return;
        }

        _hitLeft -= Time.deltaTime;

        if (_hitLeft <= 0f)
        {
            Apply(ColorFor(_state)); // 元の状態の色へ戻す
        }
    }

    /// <summary>
    /// 攻撃モーションを再生する。★予兆から硬直までを Animator が続けて再生するので、
    /// 呼ぶのは開始の1回だけ。終わりは Animation Event が EnemyAttack に知らせる。
    /// </summary>
    public void PlayAttack()
    {
        if (_animator == null)
        {
            Debug.LogWarning("[View] Animator が見つかりません", this); // 切り分け用
            return;
        }

        if (!_parameters.Contains(AttackTriggerId))
        {
            Debug.LogWarning("[View] Animator に Attack トリガーがありません", this); // 切り分け用
            return;
        }

        _animator.SetTrigger(AttackTriggerId);
    }

    private Color ColorFor(EnemyBrain.EnemyState state)
    {
        if (!_tintByState)
        {
            return _defaultColor;
        }

        switch (state)
        {
            case EnemyBrain.EnemyState.Dead:
                return _deadColor;

            case EnemyBrain.EnemyState.Attack:
                return _attackColor;

            default:
                return _defaultColor;
        }
    }

    private void Apply(Color color)
    {
        if (_renderer == null)
        {
            return;
        }

        if (_block == null)
        {
            _block = new MaterialPropertyBlock();
        }

        _renderer.GetPropertyBlock(_block);
        _block.SetColor(BaseColorId, color);
        _block.SetColor(ColorId, color);
        _renderer.SetPropertyBlock(_block);
    }
}
