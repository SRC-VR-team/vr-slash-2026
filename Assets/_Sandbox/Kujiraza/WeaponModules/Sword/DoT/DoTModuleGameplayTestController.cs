using System.Text;
using UnityEngine;

/// <summary>
/// 【Sandbox 専用・テンプレート】剣モジュール/エフェクトを録画モーションで確かめるコントローラー。
/// 新しい検証シーンはテンプレートシーンを複製し、このクラスを複製・改名して使う。
/// 標的は録画の振りが通る位置に固定配置してある（ため斬撃など、同じ振りを何度でも当てるため）。
///
///   U … _upgrade を適用（GameManager → UpgradeSystem の本番経路。同じものを繰り返すと Stack）
///   R … 標的リセット / T … 標的の表示切替 / G … 剣の有効切替 / P … Title / InStage 切替 / F9 … Snapshot
///   再生操作は <see cref="ControllerRecordingPlaybackShortcuts"/>（F1〜F8, [ ], Tab, Space, Enter ...）。
/// 標的（障害物以外）へ DoT が付与されたら、本番の敵と同じく E-6（LacerationEffectPlayer）を再生する。
/// </summary>
public sealed class DoTModuleGameplayTestController : MonoBehaviour
{
    [SerializeField]
    private UpgradeData _upgrade;

    [SerializeField]
    private ControllerRecordingPlayer _player;

    [SerializeField]
    private SwordWeapon _sword;

    [SerializeField]
    private SwordSlashEffectPlayer _effectPlayer;

    [SerializeField]
    private WeaponModuleTestTarget[] _targets;

    [SerializeField]
    private bool _startGameOnPlay = true;

    private LacerationEffectPlayer _lacerationPlayer;

    private int _initialSceneObjectCount;
    private bool _effectObserved;
    private int _effectFrameCount;
    private int _effectStartCount;
    private bool _wasEffectPlaying;
    private bool _ready;

    public ControllerRecordingPlayer Player => _player;
    public SwordWeapon Sword => _sword;
    public SwordSlashEffectPlayer EffectPlayer => _effectPlayer;
    public LacerationEffectPlayer LacerationPlayer => _lacerationPlayer;
    public WeaponModuleTestTarget[] Targets => _targets;
    public int ModuleCount => _sword != null ? _sword.Modules.Count : 0;
    public bool EffectObserved => _effectObserved;
    public int EffectFrameCount => _effectFrameCount;
    public int EffectStartCount => _effectStartCount;

    private void Awake()
    {
        if (_player == null)
            _player = FindAnyObjectByType<ControllerRecordingPlayer>();
        if (_sword == null)
            _sword = FindAnyObjectByType<SwordWeapon>();
        if (_effectPlayer == null)
            _effectPlayer = FindAnyObjectByType<SwordSlashEffectPlayer>();
        _lacerationPlayer = FindAnyObjectByType<LacerationEffectPlayer>();
    }

    private void OnEnable()
    {
        if (_player != null)
            _player.FrameApplied += OnFrameApplied;
        WeaponModuleTestTarget.DamageOverTimeApplied += OnTargetDamageOverTimeApplied;
    }

    private void OnDisable()
    {
        if (_player != null)
            _player.FrameApplied -= OnFrameApplied;
        WeaponModuleTestTarget.DamageOverTimeApplied -= OnTargetDamageOverTimeApplied;
    }

    private void OnTargetDamageOverTimeApplied(WeaponModuleTestTarget target, Vector3 point, Vector3 normal)
    {
        if (_lacerationPlayer != null && target != null && System.Array.IndexOf(_targets, target) >= 0)
            _lacerationPlayer.Play(target.transform, point, normal);
    }

    private void Start()
    {
        _initialSceneObjectCount = SwordSandboxUtility.CountSceneObjects();
        if (_startGameOnPlay && GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.Title)
            GameManager.Instance.RequestStartGame();

        _ready = true;
        LogSnapshot("READY");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.U))
            ApplyUpgrade();
        if (Input.GetKeyDown(KeyCode.R))
            ResetTargets();
        if (Input.GetKeyDown(KeyCode.T))
            SetTargetsActive(!AnyTargetActive());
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

    public void ApplyUpgrade()
    {
        if (GameManager.Instance == null || _upgrade == null)
        {
            Debug.LogWarning("[DoTModule] GameManager または UpgradeData が未設定です。", this);
            return;
        }

        GameManager.Instance.RequestUpgrade(_upgrade);
        LogSnapshot("UPGRADE_APPLIED");
    }

    public void BeginSegmentObservation()
    {
        _effectObserved = false;
        _effectFrameCount = 0;
        _effectStartCount = 0;
        _wasEffectPlaying = false;
    }

    private void OnFrameApplied(ControllerRecordingPlayer player)
    {
        if (_effectPlayer == null)
            return;

        bool playing = _effectPlayer.PlayingCount > 0;
        if (playing)
        {
            _effectObserved = true;
            _effectFrameCount++;
            if (!_wasEffectPlaying)
                _effectStartCount++;
        }

        _wasEffectPlaying = playing;
    }

    public void ResetTargets()
    {
        foreach (WeaponModuleTestTarget target in _targets)
        {
            if (target != null)
                target.ResetTarget();
        }
    }

    public void SetTargetsActive(bool active)
    {
        foreach (WeaponModuleTestTarget target in _targets)
        {
            if (target != null)
                target.gameObject.SetActive(active);
        }

        LogSnapshot($"TARGETS_ACTIVE={active}");
    }

    /// <summary>標的ごとの命中数（検証で区間ごとに記録する）。</summary>
    public int[] HitCounts()
    {
        var counts = new int[_targets.Length];
        for (int i = 0; i < _targets.Length; i++)
            counts[i] = _targets[i] != null ? _targets[i].HitCount : 0;
        return counts;
    }

    private string DotTickCounts()
    {
        var counts = new int[_targets.Length];
        for (int i = 0; i < _targets.Length; i++)
            counts[i] = _targets[i] != null ? _targets[i].DamageOverTimeTickCount : 0;
        return string.Join(",", counts);
    }

    public string Snapshot()
    {
        int sceneObjects = SwordSandboxUtility.CountSceneObjects();
        var builder = new StringBuilder(SwordSandboxUtility.Describe(_player, _sword));
        builder.Append(" sceneObjects=").Append(sceneObjects);
        builder.Append(" runtimeDelta=").Append(sceneObjects - _initialSceneObjectCount);
        builder.Append(" hits=").Append(string.Join(",", HitCounts()));
        builder.Append(" dotModules=").Append(ModuleCount);
        builder.Append(" dotTicks=").Append(DotTickCounts());
        builder.Append(" e6Playing=").Append(_lacerationPlayer != null ? _lacerationPlayer.PlayingCount : -1);
        builder.Append(" effectObserved=").Append(_effectObserved);
        builder.Append(" effectStarts=").Append(_effectStartCount);
        builder.Append(" effectFrames=").Append(_effectFrameCount);
        return builder.ToString();
    }

    public void LogSnapshot(string label = "SNAPSHOT")
    {
        Debug.Log($"[DoTModule] {label} {Snapshot()}", this);
    }

    private void OnGUI()
    {
        if (!_ready)
            return;

        GUILayout.BeginArea(new Rect(16, 16, 760, 220), GUI.skin.box);
        GUILayout.Label("DOT MODULE GAMEPLAY / F1-F8: segment / Tab: TriggerHold/Swing / R: reset targets");
        GUILayout.Label("[: previous ]: next Space: replay Enter: all L: loop Pause: pause Backspace: release");
        GUILayout.Label("U: apply module / T: targets / G: sword / P: phase / F9: snapshot");
        GUILayout.Label(Snapshot());
        GUILayout.EndArea();
    }

    private bool AnyTargetActive()
    {
        foreach (WeaponModuleTestTarget target in _targets)
        {
            if (target != null && target.gameObject.activeSelf)
                return true;
        }

        return false;
    }
}

