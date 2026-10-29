using TMPro;
using UnityEngine;

/// <summary>
/// スコア・経験値・コンボ表示（#53）。<b>描くだけ</b>で、計算も追従処理も持たない。
///   数値の実体 … ScoreSystem / LevelSystem / ComboSystem
///   位置の追従 … HudPanelAnchor（このパネルのルート・#52 と同じ Prefab）
///
/// ★このゲームのスコアはコンボ倍率で決まるので、<b>コンボ表示が最も重要</b>。
///   プレイヤーが一目で分かる必要があるのは3つ（issue の DoD）。
///     ・現在のコンボ数            → ラベルの数字
///     ・閾値までどれくらいか      → 枠の絵に焼き込み済み（"/50"等。ゲージは持たない）
///     ・1.2 倍が発動しているか    → ラベルの色 ＋ 枠の絵を丸ごと差し替え
///
/// ★毎フレーム更新しない。イベントが来たときだけ描く。
///   文字列生成も変化時だけ（TextMeshPro.SetText の書式版はアロケートしない）。
/// </summary>
public sealed class ScoreUI : MonoBehaviour
{
    [Header("スコア")]
    [SerializeField]
    private TextMeshPro _scoreLabel;

    [Header(
        "経験値。絵（zawa素材 XP_bar）は変形させず、Kujiraza/UIBarFill シェーダーでクリップする"
    )]
    [SerializeField]
    private TextMeshPro _levelLabel;

    [SerializeField]
    private SpriteRenderer _expBarRenderer;

    [Header("コンボ")]
    [SerializeField]
    private TextMeshPro _comboLabel;

    [Header("コンボの枠。ゲージではなく、通常/ブースト中で絵ごと差し替える（zawa素材）")]
    [SerializeField]
    private SpriteRenderer _comboFrameRenderer;

    [SerializeField]
    private Sprite _comboFrameNormalSprite;

    [SerializeField]
    private Sprite _comboFrameBoostSprite;

    [Header("コンボ数値の色（通常 / 1.2倍 発動中）")]
    [SerializeField]
    private Color _comboNormalColor = new Color(0.75f, 0.85f, 1f);

    [SerializeField]
    private Color _comboBoostColor = new Color(1f, 0.78f, 0.2f);

    [Header("コンボ消失の演出。失った数を一瞬出す")]
    [SerializeField]
    private TextMeshPro _comboBrokenLabel;

    [SerializeField]
    private float _brokenSeconds = 1.2f;

    private static readonly int FillAmountId = Shader.PropertyToID("_FillAmount");

    private MaterialPropertyBlock _expBlock;

    /// <summary>コンボ消失の表示が消えるまでの残り秒。0 以下なら演出は出ていない。</summary>
    private float _brokenLeft;

    private void Awake()
    {
        _expBlock = new MaterialPropertyBlock();

        HideComboBroken();
    }

    private void OnEnable()
    {
        ScoreSystem.OnScoreChanged += RedrawScore;
        LevelSystem.OnExpChanged += RedrawExp;
        LevelSystem.OnLevelUp += RedrawLevel;
        ComboSystem.OnComboChanged += RedrawCombo;
        ComboSystem.OnComboBroken += ShowComboBroken;

        PullNow();
    }

    /// <summary>
    /// ★シーン開始時はここが本番（#52 で踏んだのと同じ罠）。
    /// GameManager は Script Execution Order -100 で先に起きるので OnEnable では null チェックを
    /// すり抜けるが、各 System の Awake がまだ走っていないと初期値を引いてしまう。
    /// Start は全 Awake の後なので、ここで引き直せば必ず正しい。
    /// </summary>
    private void Start()
    {
        PullNow();
    }

    private void OnDisable()
    {
        // ★必ず外す。static event なので、外し忘れると破棄済みの UI が呼ばれ続ける。
        ScoreSystem.OnScoreChanged -= RedrawScore;
        LevelSystem.OnExpChanged -= RedrawExp;
        LevelSystem.OnLevelUp -= RedrawLevel;
        ComboSystem.OnComboChanged -= RedrawCombo;
        ComboSystem.OnComboBroken -= ShowComboBroken;
    }

    private void Update()
    {
        // ★演出が出ている間だけ動く。出ていないときは即 return（毎フレームの仕事を作らない）。
        if (_brokenLeft <= 0f)
        {
            return;
        }

        _brokenLeft -= Time.deltaTime;

        if (_brokenLeft <= 0f)
        {
            HideComboBroken();
            return;
        }

        if (_comboBrokenLabel != null)
        {
            // 文字は変えず、alpha だけ落とす（文字列を作り直さないので GC が出ない）。
            _comboBrokenLabel.alpha = Mathf.Clamp01(_brokenLeft / _brokenSeconds);
        }
    }

    private void PullNow()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return; // Sandbox で GameSystem が無くても落ちない
        }

        RedrawScore(gm.Score);
        RedrawLevel(gm.Level); // 中でゲージも引き直す
        RedrawCombo(gm.Combo, gm.ScoreMultiplier);
    }

    private void RedrawScore(int score)
    {
        if (_scoreLabel != null)
        {
            _scoreLabel.SetText($" Score : {score}");
        }
    }

    /// <summary>
    /// 経験値ゲージと、レベル表示の引き直し。
    ///
    /// ★レベルには「変わった」を伝えるイベントが無い（OnLevelUp は<b>上がったとき専用</b>）。
    ///   ResetSession は Level = 1 にしたあと OnExpChanged だけを飛ばすので、
    ///   ここで引き直さないと、ゲームオーバーで Title に戻ってもレベル表示が古いまま残る。
    ///
    /// ★AddExp の途中で呼ばれたときは、まだ Level++ 前の古い値が返る。
    ///   ただし直後に OnLevelUp が飛んで RedrawLevel が正しい値で上書きするので、
    ///   1回の AddExp が終わった時点の表示は正しくなる。
    /// </summary>
    private void RedrawExp(int exp, int next)
    {
        GameManager gm = GameManager.Instance;
        if (gm != null && _levelLabel != null)
        {
            _levelLabel.SetText("Lv {0}", gm.Level);
        }

        // ★ゲージは「今のレベルに必要な分のうち、どれだけ貯まったか」。累計 ÷ 累計にしない。
        //   AddExp の途中（Level++ 前）は 1 を超えて満タンに見えるが、直後の OnLevelUp で引き直される。
        ApplyExpFill(gm != null ? gm.ExpProgress : (next > 0 ? (float)exp / next : 0f));
    }

    /// <summary>
    /// レベル表示。★OnLevelUp を購読して更新する。
    ///
    /// LevelSystem.AddExp は OnExpChanged を<b>レベルアップ処理より前</b>に発火する。
    /// そのため OnExpChanged の中で GameManager.Level を pull すると、必ず1回ぶん古い値になる
    /// （強化は選べるのに Lv1 のまま、という形で表面化する）。
    ///
    /// 同じ理由で次の閾値も変わっているので、ここでゲージを引き直す。
    /// OnExpChanged が渡してきた next は、レベルアップ前の閾値になっている。
    /// </summary>
    private void RedrawLevel(int level)
    {
        if (_levelLabel != null)
        {
            _levelLabel.SetText("Lv {0}", level);
        }

        GameManager gm = GameManager.Instance;
        if (gm != null)
        {
            RedrawExp(gm.Exp, gm.NextExpThreshold);
        }
    }

    /// <summary>
    /// コンボ。★倍率は ComboSystem が計算した値をそのまま受け取る。
    /// 「50 を超えたら」という判定を UI 側で書き直すと、閾値を変えたときに2箇所直すことになる。
    /// </summary>
    private void RedrawCombo(int combo, float multiplier)
    {
        bool boosted = multiplier > 1f;

        if (_comboLabel != null)
        {
            if (boosted)
            {
                _comboLabel.SetText("{0}  x{1:1}", combo, multiplier);
            }
            else
            {
                _comboLabel.SetText("{0}", combo);
            }

            _comboLabel.color = boosted ? _comboBoostColor : _comboNormalColor;
        }

        // ★ゲージは持たない。枠の絵ごと通常/ブースト中で差し替える（zawa素材、"/50"等は絵に焼き込み済み）。
        if (_comboFrameRenderer != null)
        {
            Sprite frame = boosted ? _comboFrameBoostSprite : _comboFrameNormalSprite;
            if (frame != null)
            {
                _comboFrameRenderer.sprite = frame;
            }
        }
    }

    /// <summary>
    /// 積み上げが消えたことを伝える（#58）。
    /// ★OnComboChanged(0) とは別に出す。0 になったことだけでは「失った」感覚が伝わらず、
    ///   被弾のリスクが体感されない。
    /// </summary>
    private void ShowComboBroken(int lostCombo)
    {
        if (_comboBrokenLabel == null)
        {
            return;
        }

        _comboBrokenLabel.SetText("-{0}", lostCombo);
        _comboBrokenLabel.alpha = 1f;
        _comboBrokenLabel.gameObject.SetActive(true);
        _brokenLeft = _brokenSeconds;
    }

    private void HideComboBroken()
    {
        _brokenLeft = 0f;

        if (_comboBrokenLabel != null)
        {
            _comboBrokenLabel.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// ゲージの伸縮。Transform やサイズには触れず、シェーダーの _FillAmount だけ変える
    /// （HpBarUI と同じ作り）。
    /// </summary>
    private void ApplyExpFill(float ratio)
    {
        if (_expBarRenderer == null)
        {
            return;
        }

        if (_expBlock == null)
        {
            _expBlock = new MaterialPropertyBlock();
        }

        _expBarRenderer.GetPropertyBlock(_expBlock);
        _expBlock.SetFloat(FillAmountId, Mathf.Clamp01(ratio));
        _expBarRenderer.SetPropertyBlock(_expBlock);
    }
}
