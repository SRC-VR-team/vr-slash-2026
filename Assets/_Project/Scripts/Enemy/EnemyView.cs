using UnityEngine;

/// <summary>
/// 敵の見た目（#45）。<b>言われたものを出すだけ</b>で、判断も判定もしない。
///
/// 攻撃の絵は Animator が持つ（Telegraphing.anim → Attack.anim）。
/// このクラスはトリガーを渡すだけで、予兆が何秒かも、いつ当たるかも知らない。
/// ★状態ごとの色は M1 のグレーボックス用。モデルが入ったら消してよい。
/// </summary>
public sealed class EnemyView : MonoBehaviour
{
    [Header("再生する Animator。未設定なら親から探す")]
    [SerializeField]
    private Animator _animator;

    [Header("色を変える対象。未設定なら子から探す")]
    [SerializeField]
    private Renderer _renderer;

    [Header("攻撃中・死亡の色（M1 のグレーボックス用）")]
    [SerializeField]
    private Color _attackColor = new Color(1f, 0.82f, 0.15f); // 黄

    [SerializeField]
    private Color _deadColor = new Color(0.28f, 0.28f, 0.3f); // 灰

    // ★Animator のパラメータ名は文字列で毎回渡すとタイプミスに気づけないので ID にしておく。
    //   名前は EnemyGrunt.controller の Parameters と完全に一致していること。
    private static readonly int AttackTriggerId = Animator.StringToHash("Attack");

    // ★マテリアルそのものを書き換えると（_renderer.material）、敵1体ごとに
    //   マテリアルの複製が作られて増えていく。MaterialPropertyBlock なら複製されない。
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color"); // Built-in

    private MaterialPropertyBlock _block;

    /// <summary>攻撃していないときの色。Prefab のマテリアルから起動時に取る。</summary>
    private Color _defaultColor = Color.white;

    private void Awake()
    {
        if (_animator == null)
        {
            _animator = GetComponentInParent<Animator>();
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
        Apply(ColorFor(state));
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

        _animator.SetTrigger(AttackTriggerId);
    }

    private Color ColorFor(EnemyBrain.EnemyState state)
    {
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
