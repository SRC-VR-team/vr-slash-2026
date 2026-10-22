using UnityEngine;

/// <summary>
/// ゲームオーバー表示（#54）。演出テキストを出し、数秒後に自動で Title へ戻す。
///
/// ★<b>船に固定</b>する（Dock ではない）。死んだ場所がステージのどこか分からないため、
///   世界に固定すると視界の外に出ることがある。DockPanel とは固定先が逆なので注意。
///
/// ★このコンポーネント自身は非アクティブにしない（DockPanel と同じ理由）。
/// </summary>
public sealed class GameOverPanel : MonoBehaviour
{
    [Header("出し入れする見た目のルート。★このスクリプトが載る物とは別にする")]
    [SerializeField]
    private GameObject _visualRoot;

    [Header("演出を見せてから Title へ戻すまで（秒）")]
    [SerializeField]
    private float _autoReturnSeconds = 4f;

    [Header("アンカーが取れないときに船の前へ出す距離（m）")]
    [SerializeField]
    private float _fallbackDistance = 2f;

    [SerializeField]
    private float _fallbackHeight = 1.4f;

    /// <summary>
    /// コンティニュー用の置き場所（M1 では非表示）。
    /// 接続先は GameManager.RequestContinue() で確定済みなので、後から有効化するだけでよい。
    /// </summary>
    [Header("コンティニュー（M1 は非表示のまま）")]
    [SerializeField]
    private GameObject _continueButton;

    private bool _isOpen;
    private CrtUiTransition _transition;

    private CrtUiTransition Transition => _transition ??= new CrtUiTransition(this, _visualRoot);

    /// <summary>Title へ戻すまでの残り秒。開いている間だけ動く。</summary>
    private float _returnLeft;

    /// <summary>戻る要求を出したか。★1回だけにする。</summary>
    private bool _returnRequested;

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        Refresh();
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        _transition?.Stop();
    }

    private void Start()
    {
        Refresh();
    }

    private void Update()
    {
        // ★開いている間だけ動く。閉じているときは1行目で抜ける。
        if (!_isOpen || _returnRequested)
        {
            return;
        }

        _returnLeft -= Time.deltaTime;
        if (_returnLeft > 0f)
        {
            return;
        }

        // ★2回呼ばない。RequestReturnToTitle は ResetSession を伴うので、
        //   連続で飛ばすと初期化が二重に走る。
        _returnRequested = true;
        GameManager.Instance?.RequestReturnToTitle();
    }

    /// <summary>★船に追従する。船が止まっていない場合でも表示が置いていかれない。</summary>
    private void LateUpdate()
    {
        if (_isOpen)
        {
            PlaceOnShip();
        }
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        Refresh();
    }

    private void Refresh()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return;
        }

        if (gm.Phase == GamePhase.GameOver)
        {
            Open();
        }
        else
        {
            Close();
        }
    }

    [ContextMenu("テスト：開く")]
    public void Open()
    {
        if (_isOpen)
        {
            return; // タイマーを巻き戻さない
        }

        PlaceOnShip();

        _isOpen = true;
        _returnRequested = false;
        _returnLeft = _autoReturnSeconds;

        if (_continueButton != null)
        {
            _continueButton.SetActive(false); // M1 では出さない
        }

        Transition.SetVisible(true);
    }

    [ContextMenu("テスト：閉じる")]
    public void Close()
    {
        // ★_isOpen による早期 return を置かない。
        //   起動時は _isOpen が false なので、そこで抜けると Prefab に保存された表示状態が
        //   そのまま残る（Title なのにパネルが出たままになる）。閉じる指示は常に実行する。

        _isOpen = false;

        Transition.SetVisible(false);
    }

    /// <summary>
    /// 船の結果表示位置に置く。ShipAnchor（#32・PlayerRig 側）がまだ無い場合は、
    /// 船の正面に出す。★取れなければフォールバック、が Registry の鉄則。
    /// </summary>
    private void PlaceOnShip()
    {
        if (ShipAnchorRegistry.TryGet(ShipAnchorId.ResultPanel, out Pose pose))
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            return;
        }

        Transform ship = PlayerRegistry.Player;
        if (ship == null)
        {
            return; // Prefab に置いたままの位置で出す（Sandbox 対応）
        }

        Vector3 forward = ship.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.forward;
        }

        forward.Normalize();

        transform.SetPositionAndRotation(
            ship.position + forward * _fallbackDistance + Vector3.up * _fallbackHeight,
            Quaternion.LookRotation(forward, Vector3.up)
        );
    }
}
