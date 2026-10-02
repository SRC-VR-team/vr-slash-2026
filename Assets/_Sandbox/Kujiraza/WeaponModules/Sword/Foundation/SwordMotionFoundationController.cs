using UnityEngine;

/// <summary>
/// 【Sandbox 専用】録画モーション再生の基盤シーン用コントローラー。
/// 剣モジュール/エフェクトは載せず、「録画どおりに右手・剣・入力が動くか」だけを見る。
/// モジュール検証シーンは Sword/Templates を複製して作る（Gun の Foundation / 各モジュールと同じ分担）。
///
///   G … 剣（SwordWeapon の GameObject）の有効/無効
///   P … Title / InStage 切替
///   F9 … Snapshot をログへ
///   再生操作は <see cref="ControllerRecordingPlaybackShortcuts"/>。
/// </summary>
public sealed class SwordMotionFoundationController : MonoBehaviour
{
    [SerializeField]
    private ControllerRecordingPlayer _player;

    [SerializeField]
    private SwordWeapon _sword;

    [SerializeField]
    private bool _startGameOnPlay = true;

    private int _initialSceneObjectCount;

    public ControllerRecordingPlayer Player => _player;
    public SwordWeapon Sword => _sword;

    private void Awake()
    {
        if (_player == null)
            _player = FindAnyObjectByType<ControllerRecordingPlayer>();
        if (_sword == null)
            _sword = FindAnyObjectByType<SwordWeapon>();
    }

    private void Start()
    {
        _initialSceneObjectCount = SwordSandboxUtility.CountSceneObjects();
        if (_startGameOnPlay && GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.Title)
            GameManager.Instance.RequestStartGame();

        LogSnapshot("READY");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.G) && _sword != null)
        {
            _sword.gameObject.SetActive(!_sword.gameObject.activeSelf);
            LogSnapshot($"SWORD_ACTIVE={_sword.gameObject.activeSelf}");
        }

        if (Input.GetKeyDown(KeyCode.P))
            SwordSandboxUtility.TogglePhase();
        if (Input.GetKeyDown(KeyCode.F9))
            LogSnapshot("SNAPSHOT");
    }

    public string Snapshot()
    {
        int sceneObjects = SwordSandboxUtility.CountSceneObjects();
        return $"{SwordSandboxUtility.Describe(_player, _sword)} sceneObjects={sceneObjects} "
            + $"runtimeDelta={sceneObjects - _initialSceneObjectCount}";
    }

    public void LogSnapshot(string label = "SNAPSHOT")
    {
        Debug.Log($"[SwordMotionFoundation] {label} {Snapshot()}", this);
    }
}
