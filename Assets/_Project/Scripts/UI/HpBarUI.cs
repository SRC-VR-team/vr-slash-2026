using TMPro;
using UnityEngine;

/// <summary>
/// HP 表示（#52）。<b>描くだけ</b>で、HP の実体も追従処理も持たない。
///   HP の実体   … HpSystem（PlayerRig 側に HP 変数を作らない）
///   位置の追従 … HudPanelAnchor（このパネルのルート）
///
/// ★Canvas は使わない。VR では uGUI の平面より、実物のメッシュのほうが世界に馴染む。
///   ゲージ = Quad の localScale、数値 = TextMeshPro（Canvas 不要の 3D 版）。
///
/// ★pull と push はセットで使う（§3.1）。
///   イベントは「変化」しか伝えないので、購読だけだと最初の被弾まで何も表示されない。
/// </summary>
public sealed class HpBarUI : MonoBehaviour
{
    [Header("ゲージのピボット。★左端に置き、X スケールで伸縮させる")]
    [SerializeField]
    private Transform _barPivot;

    [Header("ゲージの板。色を変える対象")]
    [SerializeField]
    private Renderer _barRenderer;

    [Header("数値。文字よりバーで読ませるので、無くてもよい")]
    [SerializeField]
    private TextMeshPro _label;

    [Header("残量に応じた色（0 = 空 / 1 = 満タン）")]
    [SerializeField]
    private Gradient _color;

    // ★マテリアルそのものを書き換えると（_renderer.material）複製が作られる。
    //   MaterialPropertyBlock なら複製されない（EnemyView と同じ理由）。
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color"); // Built-in

    private MaterialPropertyBlock _block;

    /// <summary>
    /// 満タンのときのピボットの X スケール。
    /// ★1 とは限らない（この Prefab は 9.2）。ratio をそのまま代入するとバーが消えるので、
    ///   Prefab に置かれた値を「満タン」とみなして掛ける。板の長さを変えてもコードは触らずに済む。
    /// </summary>
    private float _fullScaleX = 1f;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();

        if (_barPivot != null)
        {
            _fullScaleX = _barPivot.localScale.x;
        }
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

        if (_barPivot != null)
        {
            // ★子（Quad）は localPosition.x = +0.5 に置いてあるので、
            //   親をこの軸で縮めると左端を固定したまま短くなる。
            Vector3 scale = _barPivot.localScale;
            scale.x = _fullScaleX * ratio;
            _barPivot.localScale = scale;
        }

        ApplyBarColor(_color.Evaluate(ratio));

        if (_label != null)
        {
            // ★文字列生成は変化したときだけ（毎フレーム更新しない）。GC 対策。
            _label.SetText("{0:0}", hp);
        }
    }

    private void ApplyBarColor(Color color)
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
        _block.SetColor(BaseColorId, color);
        _block.SetColor(ColorId, color);
        _barRenderer.SetPropertyBlock(_block);
    }
}
