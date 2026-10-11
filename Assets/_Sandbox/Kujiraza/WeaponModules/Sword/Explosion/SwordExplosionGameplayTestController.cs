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
/// </summary>
public sealed class SwordExplosionGameplayTestController : MonoBehaviour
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

    private int _initialSceneObjectCount;
    private bool _effectObserved;
    private int _effectFrameCount;
    private int _effectStartCount;
    private bool _wasEffectPlaying;
    private bool _ready;

    public ControllerRecordingPlayer Player => _player;
    public SwordWeapon Sword => _sword;
    public SwordSlashEffectPlayer EffectPlayer => _effectPlayer;
    public WeaponModuleTestTarget[] Targets => _targets;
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
    }

    private void OnEnable()
    {
        if (_player != null)
            _player.FrameApplied += OnFrameApplied;
    }

    private void OnDisable()
    {
        if (_player != null)
            _player.FrameApplied -= OnFrameApplied;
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
            Debug.LogWarning("[SwordExplosion] GameManager または UpgradeData が未設定です。", this);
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

    public string Snapshot()
    {
        int sceneObjects = SwordSandboxUtility.CountSceneObjects();
        var builder = new StringBuilder(SwordSandboxUtility.Describe(_player, _sword));
        builder.Append(" sceneObjects=").Append(sceneObjects);
        builder.Append(" runtimeDelta=").Append(sceneObjects - _initialSceneObjectCount);
        builder.Append(" hits=").Append(string.Join(",", HitCounts()));
        builder.Append(" targets=[");
        for (int i = 0; i < _targets.Length; i++)
        {
            if (i > 0)
                builder.Append("; ");
            builder.Append(_targets[i] != null ? _targets[i].Snapshot() : "missing");
        }
        builder.Append(']');
        builder.Append(" effectObserved=").Append(_effectObserved);
        builder.Append(" effectStarts=").Append(_effectStartCount);
        builder.Append(" effectFrames=").Append(_effectFrameCount);
        return builder.ToString();
    }

    public void LogSnapshot(string label = "SNAPSHOT")
    {
        Debug.Log($"[SwordExplosion] {label} {Snapshot()}", this);
    }

    private void OnGUI()
    {
        if (!_ready)
            return;

        GUILayout.BeginArea(new Rect(16, 16, 760, 300), GUI.skin.box);
        GUILayout.Label("SWORD EXPLOSION GAMEPLAY / F1-F8: segment / Tab: TriggerHold/Swing / R: reset targets");
        GUILayout.Label("[: previous ]: next Space: replay Enter: all L: loop Pause: pause Backspace: release");
        GUILayout.Label("U: apply module / T: targets / G: sword / P: phase / F9: snapshot");
        GUILayout.Label(SwordSandboxUtility.Describe(_player, _sword));
        for (int i = 0; i < _targets.Length; i++)
        {
            WeaponModuleTestTarget target = _targets[i];
            if (target != null)
            {
                string damage = target.HasLastDamage ? target.LastDamage.Amount.ToString("0.##") : "none";
                GUILayout.Label($"Target {i + 1}: HP={target.Hp:0.##} hits={target.HitCount} last={damage}");
            }
        }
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
