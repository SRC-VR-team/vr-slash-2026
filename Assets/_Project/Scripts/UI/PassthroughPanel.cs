using TMPro;
using UnityEngine;

/// <summary>
/// パススルー中に出す「ゲームに戻る」パネル（#54 / #56）。
///
/// ★これが無いと実機で詰む。最終ステージをクリアすると Cleared → Passthrough に入るが、
///   Title へ戻す操作がどこにも無く、アプリを終了するしかなくなる。
///   VrPointer が Passthrough でも Ray を飛ばすようにしてあるのは、この相手のため。
///
/// ★ボタンを子に分けず、パネル自身が IPointerTarget を実装している。
///   押せる場所が1つしか無いので、板のどこを指しても戻れるほうが現実世界の中では探しやすい。
///   （選択肢が複数ある DockPanel / UpgradeSelectPanel はボタンを子に分けている）
///
/// ★位置は HudPanelAnchor（頭固定）に任せる。現実のどこを向いても視界に入る必要があるため。
///   このクラスは配置を持たない。
///
/// ★リザルト（ResultBoard）も同じ板（_visualRoot の子）に載せて、ボタンと一緒に開閉する。
///   開くのは Passthrough に入ってから少し待った後（現実の映像に切り替わったのを見せてから出す）。
///   リザルトの数字は開くときに渡す。ResultBoard 側はフェーズも位置も知らない。
///
/// ★このコンポーネント自身は非アクティブにしない。
///   自分を SetActive(false) すると OnDisable で購読が外れ、
///   次に Passthrough に入ったことを聞けず二度と出なくなる。出し入れするのは _visualRoot だけ。
/// </summary>
public sealed class PassthroughPanel : MonoBehaviour, IPointerTarget
{
    [Header("出し入れする見た目のルート。★このスクリプトが載る物とは別にする")]
    [SerializeField]
    private GameObject _visualRoot;

    [SerializeField]
    private TMP_Text _text;

    [Header("テキストの色（通常 / 指されている）")]
    [SerializeField]
    private Color _normalColor = new Color(0.2f, 0.24f, 0.3f);

    [SerializeField]
    private Color _highlightColor = new Color(0.4f, 0.9f, 1f);

    [Header("カードの表面（厚めの板の前面に重ねて置く）")]
    [SerializeField]
    private SpriteRenderer _faceRenderer;

    [Header("表面の絵（通常 / 指されている）")]
    [SerializeField]
    private Sprite _faceNormalSprite;

    [SerializeField]
    private Sprite _faceHighlightSprite;

    [Header("一緒に出すリザルト（_visualRoot の子）。無ければボタンだけ出す")]
    [SerializeField]
    private ResultBoard _resultBoard;

    [Header("Passthrough に入ってから開くまで（秒）")]
    [SerializeField]
    private float _openDelaySeconds = 1f;

    private bool _isOpen;

    /// <summary>Passthrough に入って、開くのを待っている間だけ true。</summary>
    private bool _openPending;

    private float _openAt;
    private CrtUiTransition _transition;

    private CrtUiTransition Transition => _transition ??= new CrtUiTransition(this, _visualRoot);

    private void Awake()
    {
        ApplyColor(_normalColor);
        ApplyFace(_faceNormalSprite);
    }

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        Refresh();
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        _transition?.Stop();
        _openPending = false;
    }

    /// <summary>
    /// ★シーン開始時はここが本番。GameManager は Execution Order -100 で先に起きるため、
    /// OnEnable では各 System の Awake がまだ走っていないことがある（#52 で踏んだのと同じ罠）。
    /// </summary>
    private void Start()
    {
        Refresh();
    }

    private void Update()
    {
        // ★待っている間だけ動く。それ以外は1行目で抜ける。
        if (!_openPending || Time.time < _openAt)
        {
            return;
        }

        _openPending = false;
        Open();
    }

    public void OnPointerEnter()
    {
        ApplyColor(_highlightColor);
        ApplyFace(_faceHighlightSprite);
    }

    public void OnPointerExit()
    {
        ApplyColor(_normalColor);
        ApplyFace(_faceNormalSprite);
    }

    [ContextMenu("テスト：ゲームに戻る")]
    public void OnPointerSelect()
    {
        // 閉じている間は反応しない。非アクティブ中に指されることは無いはずだが、
        // ContextMenu から呼べるので念のため。
        if (!_isOpen || _transition.IsAnimating)
        {
            return;
        }

        // ★判断はしない。窓口に渡すだけ。ResetSession を伴うのは PhaseManager 側の仕事。
        GameManager.Instance?.RequestReturnToTitle();
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        Refresh();
    }

    /// <summary>開くか閉じるかを決める唯一の場所。</summary>
    private void Refresh()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return; // Sandbox で GameSystem が無くても落ちない
        }

        if (gm.Phase == GamePhase.Passthrough)
        {
            // ★開いている・待っている最中に呼ばれても、待ち時間を数え直さない。
            if (!_isOpen && !_openPending)
            {
                _openPending = true;
                _openAt = Time.time + _openDelaySeconds;
            }
        }
        else
        {
            _openPending = false;
            Close();
        }
    }

    [ContextMenu("テスト：開く")]
    public void Open()
    {
        if (_resultBoard != null)
        {
            GameManager gm = GameManager.Instance;
            _resultBoard.Bind(gm != null ? gm.LastRun : null);
        }

        _isOpen = true;

        Transition.SetVisible(true);
    }

    [ContextMenu("テスト：閉じる")]
    public void Close()
    {
        // ★_isOpen による早期 return を置かない。
        //   起動時は _isOpen が false なので、そこで抜けると Prefab に保存された表示状態が
        //   そのまま残る（Title なのにパネルが出たままになる）。閉じる指示は常に実行する。

        // ★消える前にハイライトを戻す。ポインタは消えた対象に OnPointerExit を呼べない。
        ApplyColor(_normalColor);
        ApplyFace(_faceNormalSprite);

        _isOpen = false;

        Transition.SetVisible(false);
    }

    private void ApplyColor(Color color)
    {
        if (_text == null)
        {
            return;
        }

        _text.color = color;
    }

    private void ApplyFace(Sprite sprite)
    {
        if (_faceRenderer == null || sprite == null)
        {
            return;
        }

        _faceRenderer.sprite = sprite;
    }
}
