using System.Text;
using UnityEngine;

/// <summary>#150 の剣斬撃エフェクトを、固定録画モーションで確認するSandboxコントローラー。</summary>
public sealed class SwordSlashEffectGameplayTestController : MonoBehaviour
{
    [SerializeField] private ControllerRecordingPlayer _player;
    [SerializeField] private SwordWeapon _sword;
    [SerializeField] private SwordSlashEffectPlayer _effectPlayer;
    [SerializeField] private WeaponModuleTestTarget[] _targets;
    [SerializeField] private bool _startGameOnPlay = true;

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
            ApplyModule();
        if (Input.GetKeyDown(KeyCode.R))
            ResetTargets();
        if (Input.GetKeyDown(KeyCode.T))
            SetTargetsActive(!AnyTargetActive());
        if (Input.GetKeyDown(KeyCode.G) && _sword != null)
            _sword.gameObject.SetActive(!_sword.gameObject.activeSelf);
        if (Input.GetKeyDown(KeyCode.P))
            SwordSandboxUtility.TogglePhase();
        if (Input.GetKeyDown(KeyCode.F9))
            LogSnapshot("SNAPSHOT");
    }

    /// <summary>#150 は SwordWeapon に組み込み済みの SwordSlashEffectPlayer を使うため、参照と有効状態を確認する。</summary>
    public void ApplyModule()
    {
        if (_sword == null || _effectPlayer == null)
        {
            Debug.LogWarning("[SwordSlashEffectTest] SwordWeapon または SwordSlashEffectPlayer が未設定です。", this);
            return;
        }

        if (!_sword.gameObject.activeSelf)
            _sword.gameObject.SetActive(true);
        LogSnapshot("MODULE_APPLIED");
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
            if (target != null) target.ResetTarget();
    }

    public void SetTargetsActive(bool active)
    {
        foreach (WeaponModuleTestTarget target in _targets)
            if (target != null) target.gameObject.SetActive(active);
        LogSnapshot($"TARGETS_ACTIVE={active}");
    }

    public int[] HitCounts()
    {
        var counts = new int[_targets.Length];
        for (int i = 0; i < _targets.Length; i++)
            counts[i] = _targets[i] != null ? _targets[i].HitCount : 0;
        return counts;
    }

    public string Snapshot()
    {
        int objects = SwordSandboxUtility.CountSceneObjects();
        var builder = new StringBuilder(SwordSandboxUtility.Describe(_player, _sword));
        builder.Append(" sceneObjects=").Append(objects);
        builder.Append(" runtimeDelta=").Append(objects - _initialSceneObjectCount);
        builder.Append(" hits=").Append(string.Join(",", HitCounts()));
        builder.Append(" effectObserved=").Append(_effectObserved);
        builder.Append(" effectStarts=").Append(_effectStartCount);
        builder.Append(" effectFrames=").Append(_effectFrameCount);
        return builder.ToString();
    }

    public void LogSnapshot(string label = "SNAPSHOT")
    {
        Debug.Log($"[SwordSlashEffectTest] {label} {Snapshot()}", this);
    }

    private bool AnyTargetActive()
    {
        foreach (WeaponModuleTestTarget target in _targets)
            if (target != null && target.gameObject.activeSelf) return true;
        return false;
    }

    private void OnGUI()
    {
        if (!_ready)
            return;

        // 旧 SwordSlashGameplayTest と同じ位置・サイズ・GUI.skin.box を使い、
        // 操作説明だけを収録モーション用へ置き換える。
        GUILayout.BeginArea(new Rect(16, 16, 760, 220), GUI.skin.box);
        GUILayout.Label("#150 SWORD SLASH GAMEPLAY / F1-F8: segment / Tab: TriggerHold/Swing / R: reset targets");
        GUILayout.Label("[: previous ]: next Space: replay Enter: all L: loop Pause: pause Backspace: release");
        GUILayout.Label("U: apply module / T: targets / G: sword / P: phase / F9: snapshot / #204: right-trigger injection pending");
        GUILayout.Label(Snapshot());
        GUILayout.EndArea();
    }
}
