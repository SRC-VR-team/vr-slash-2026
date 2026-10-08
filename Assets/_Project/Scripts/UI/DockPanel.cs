using UnityEngine;

/// <summary>
/// Dock（スタート地点）の操作パネル（#54）。
/// <b>「画面」ではなく「世界に置かれた物」</b>として作る。ワンシーン構成なので、
/// スタートやコンフィグは Dock に設置されたパネルであって、フェードインする 2D 画面ではない。
///
/// ★Dock は<b>世界に固定</b>する（船に付けない）。船に付けるとステージ中も付いてきてしまう。
///   位置は StageAnchorRegistry から自分で取る。これで UI 担当は Stage.prefab を一度も開かない（§3.3）。
///
/// ★このコンポーネント自身は非アクティブにしない。
///   自分を SetActive(false) すると OnDisable で購読が外れ、次に Title へ戻ったことを
///   聞けなくなって二度と開かなくなる。出し入れするのは _visualRoot だけ。
/// </summary>
public sealed class DockPanel : MonoBehaviour
{
    [Header("出し入れする見た目のルート。★このスクリプトが載る物とは別にする")]
    [SerializeField]
    private GameObject _visualRoot;

    [Header("閉じる前にハイライトを戻すボタン")]
    [SerializeField]
    private DockButton[] _buttons;

    private bool _isOpen;

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;

        // ★イベントは「変化」しか伝えない。Play 開始直後は Title のままで一度も飛ばない。
        Refresh();
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>
    /// ★シーン開始時はここが本番。GameManager は Execution Order -100 で先に起きるため、
    /// OnEnable では各 System の Awake がまだ走っていないことがある（#52 で踏んだのと同じ罠）。
    /// </summary>
    private void Start()
    {
        Refresh();
    }

    /// <summary>スタートボタン。★判断はしない。窓口に渡すだけ。</summary>
    public void StartGame()
    {
        GameManager.Instance?.RequestStartGame();
    }

    /// <summary>コンフィグ。M1 は枠だけ用意して中身は作らない。</summary>
    public void OpenConfig()
    {
        Debug.Log("[DockPanel] コンフィグは M1 では未実装です。", this);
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
            return; // Sandbox で GameSystem が無くても落ちない。手で Open() を呼べる
        }

        if (gm.Phase == GamePhase.Title)
        {
            Open();
        }
        else
        {
            Close();
        }
    }

    /// <summary>
    /// ★位置は開くたびに取り直す。Dock の位置は Stage オーナーが StageAnchor を
    ///   動かすだけで反映される（UI 側は Stage.prefab を開かない）。
    /// </summary>
    [ContextMenu("テスト：開く")]
    public void Open()
    {
        PlaceAtDock();

        _isOpen = true;

        if (_visualRoot != null)
        {
            _visualRoot.SetActive(true);
        }
    }

    [ContextMenu("テスト：閉じる")]
    public void Close()
    {
        // ★_isOpen による早期 return を置かない。
        //   起動時は _isOpen が false なので、そこで抜けると Prefab に保存された表示状態が
        //   そのまま残る（Title なのにパネルが出たままになる）。閉じる指示は常に実行する。

        ResetHighlights();

        _isOpen = false;

        if (_visualRoot != null)
        {
            _visualRoot.SetActive(false);
        }
    }

    /// <summary>
    /// ★読むのは Dock ではなく DockPanel。
    ///   Dock は「船が停まる位置」で ShipMover が読んでいるので、そちらを読むと
    ///   パネルが船と同じ点に出て、プレイヤーの中にボタンが埋まる。
    ///
    /// Dock はチャンクに属さないので stageId = 0 で引く。
    /// </summary>
    private void PlaceAtDock()
    {
        if (StageAnchorRegistry.TryGet(StageAnchorId.DockPanel, 0, out Pose pose))
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        // 取れなければ Prefab に置いたままの位置で動く（Sandbox 対応）
    }

    private void ResetHighlights()
    {
        if (_buttons == null)
        {
            return;
        }

        foreach (DockButton button in _buttons)
        {
            if (button != null)
            {
                button.ResetHighlight();
            }
        }
    }
}
