using TMPro;
using UnityEngine;

/// <summary>
/// HP 表示（#52）。<b>描くだけ</b>で、HP の実体も追従処理も持たない。
///   HP の実体   … HpSystem（PlayerRig 側に HP 変数を作らない）
///   位置の追従 … HudPanelAnchor（このパネルのルート）
///
/// ★Canvas は使わない。VR では uGUI の平面より、実物のメッシュのほうが世界に馴染む。
///
/// ★ゲージの絵（pngアート）は一切変形させない。
///   9-slice（Sliced Sprite）で伸縮させると角の丸みが潰れて楕円のように見え、
///   SpriteMask で隠す方式も試したが構成要素が多く不安定だったため、
///   最終的に E7LaserEffect と同じ「シェーダーでクリップする」方式にした。
///   `Kujiraza/UIBarFill` シェーダーが `_FillAmount` を超えた部分の描画を discard するので、
///   Transform や Sprite のサイズには一切触れず、MaterialPropertyBlock の値だけを変える。
/// </summary>
public sealed class HpBarUI : MonoBehaviour
{
    [Header("ゲージの絵。Material は Kujiraza/UIBarFill シェーダーを使うこと")]
    [SerializeField]
    private SpriteRenderer _barRenderer;

    [Header("数値。文字よりバーで読ませるので、無くてもよい")]
    [SerializeField]
    private TextMeshPro _label;

    [Header("残量に応じた色（0 = 空 / 1 = 満タン）。pngの色に掛け合わせる")]
    [SerializeField]
    private Gradient _color;

    private static readonly int FillAmountId = Shader.PropertyToID("_FillAmount");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private MaterialPropertyBlock _block;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        HpSystem.OnHpChanged += Redraw;

        // 実行中に一度隠して再表示したとき（#56 のパススルー切り替えなど）のため。
        PullNow();
    }

    /// <summary>
    /// ★シーン開始時はここが本番。
    ///
    /// GameManager は Script Execution Order -100 で先に起きるので、OnEnable の時点で
    /// Instance は既に居る（＝null チェックをすり抜ける）。しかし HpSystem は既定順(0)で、
    /// この UI と順番が決まらない。HpSystem.Awake() の `Hp = _maxHp` より先に読むと、
    /// MaxHp だけ 100（SerializeField なのでデシリアライズ済み）、Hp は 0（自動プロパティの
    /// 既定値）という食い違った値を引いてしまい、バーが空で始まる。
    ///
    /// Start はシーン上の全 Awake が終わってから走るので、ここで引き直せば必ず正しい。
    /// </summary>
    private void Start()
    {
        PullNow();
    }

    private void OnDisable()
    {
        // ★必ず外す。static event なので、外し忘れると破棄済みの UI が呼ばれ続ける。
        HpSystem.OnHpChanged -= Redraw;
    }

    private void PullNow()
    {
        GameManager gm = GameManager.Instance;
        if (gm != null)
        {
            Redraw(gm.Hp, gm.MaxHp);
        }
    }

    /// <summary>
    /// HpSystem からの通知と、pull の両方がここに来る。
    /// ResetStage / ResetSession も OnHpChanged を飛ばすので、満タンに戻るのは自動。
    /// </summary>
    private void Redraw(float hp, float maxHp)
    {
        float ratio = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;

        ApplyFill(ratio, _color.Evaluate(ratio));

        if (_label != null)
        {
            // ★文字列生成は変化したときだけ（毎フレーム更新しない）。GC 対策。
            _label.SetText($"{hp}/{maxHp}");
        }
    }

    /// <summary>
    /// ★material を直接触るとマテリアルが複製されて増える。
    ///   MaterialPropertyBlock なら複製されない（HpBarUI 旧実装 / EnemyView と同じ理由）。
    /// </summary>
    private void ApplyFill(float ratio, Color color)
    {
        if (_barRenderer == null)
        {
            return;
        }

        if (_block == null)
        {
            _block = new MaterialPropertyBlock();
        }

        _barRenderer.GetPropertyBlock(_block);
        _block.SetFloat(FillAmountId, ratio);
        _block.SetColor(ColorId, color);
        _barRenderer.SetPropertyBlock(_block);
    }
}
