using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

/// <summary>
/// #164専用。U:リベンジ、J:ドレイン、Z/X/C:HP高/30%/低（数字キーはSandboxPhaseDriverのフェーズ遷移と衝突するため使わない）、R:標的リセット、
/// T:的の有効切替、G:剣の有効切替、P:ゲーム終了/再開、F9:Snapshot。
/// GUIと録画操作はSwordSlashEffectGameplayTestに合わせる。
/// 自動検証はEditorメニューから明示的に開始する。
/// </summary>
public sealed class SwordRevengeGameplayTestController : MonoBehaviour
{
    // 1回の振りで敵2体に当たる録画区間（Swing#9: Target 2, 3）。同じ振りでの回復後命中の確認に必要。
    private const int VerificationSwingIndex = 8;

    [SerializeField] private UpgradeData _upgrade;
    [SerializeField] private UpgradeData _drain;
    [SerializeField] private UpgradeCatalog _catalog;
    [SerializeField] private ControllerRecordingPlayer _player;
    [SerializeField] private SwordWeapon _sword;
    [SerializeField] private WeaponModuleTestTarget[] _targets;
    [SerializeField] private bool _startGameOnPlay = true;

    private readonly List<string> _evidence = new List<string>();
    private Coroutine _verification;
    private Coroutine _manualSession;
    private Stack<IEnumerator> _verificationSteps;
    private float _expectedDamage;
    private float _baseDamage;
    private string _hitError;
    private int _observedHits;
    private int _drainActivations;
    private bool _healOnNextHit;
    private bool _healedDuringSwing;
    private int? _healedSwingId;
    private int _hitsAfterHealInSameSwing;
    private bool _checkingHits;
    private float _previousCaptureDeltaTime;
    private bool _previousRunInBackground;
    private UnityEngine.Random.State _previousRandomState;
    private int _initialSceneObjectCount;
    private float? _lastHitDamage;
    private SwordSlashEffectPlayer _effectPlayer;
    private int _normalEffectEvents;
    private int _enhancedEffectEvents;
    private int _verificationNormalEffects;
    private int _verificationEnhancedEffects;
    private bool _checkingEffects;
    private bool _expectedEnhancedEffect;
    private string _effectError;
    private string _lastEffectKind = "none";
    private int _lastEffectSwingId;
    private bool _ready;
    private HpSystem _hpSystem;

    public string Result { get; private set; } = "Not run";
    public string ResultPath => Path.GetFullPath("Temp/AgentVerify/RevengeModule/result.txt");
    private WeaponModuleHost Host => _sword.GetComponent<WeaponModuleHost>();
    private GameManager Manager => GameManager.Instance;

    private void OnEnable()
    {
        if (_sword != null)
        {
            _sword.OnHitLanded += TrackLastHit;
            _effectPlayer = _sword.GetComponent<SwordSlashEffectPlayer>();
        }
        if (_effectPlayer != null)
        {
            _effectPlayer.EffectPlayed += ObserveNormalEffect;
            _effectPlayer.EnhancedEffectPlayed += ObserveEnhancedEffect;
        }
    }

    private void Start()
    {
        _baseDamage = (float)Field(_sword, "_damage").GetValue(_sword);
        _hpSystem = FindAnyObjectByType<HpSystem>();
        _initialSceneObjectCount = SwordSandboxUtility.CountSceneObjects();
        if (_startGameOnPlay && Manager != null && Manager.Phase == GamePhase.Title)
            Manager.RequestStartGame();
        _ready = true;
        Debug.Log("[RevengeTest] READY " + Snapshot(), this);
    }

    private void Update()
    {
        if (_verification != null || _manualSession != null)
            return;
        if (Input.GetKeyDown(KeyCode.U)) ApplyUpgrade(_upgrade);
        if (Input.GetKeyDown(KeyCode.J)) ApplyUpgrade(_drain);
        if (Input.GetKeyDown(KeyCode.Z)) SetHpForManualCheck(1f);
        if (Input.GetKeyDown(KeyCode.X)) SetHpForManualCheck(0.3f);
        if (Input.GetKeyDown(KeyCode.C)) SetHpForManualCheck(0.1f);
        if (Input.GetKeyDown(KeyCode.R)) ResetTargets();
        if (Input.GetKeyDown(KeyCode.T)) SetTargetsActive(!AnyTargetActive());
        if (Input.GetKeyDown(KeyCode.G)) _sword.gameObject.SetActive(!_sword.gameObject.activeSelf);
        if (Input.GetKeyDown(KeyCode.P)) RestartForManualCheck();
        if (Input.GetKeyDown(KeyCode.F9)) Debug.Log("[RevengeTest] " + Snapshot(), this);
    }

    public void ApplyUpgrade(UpgradeData upgrade)
    {
        if (Manager != null && upgrade != null)
            Manager.RequestUpgrade(upgrade);
    }

    public void ResetTargets()
    {
        _lastHitDamage = null;
        foreach (WeaponModuleTestTarget target in _targets)
            if (target != null) target.ResetTarget();
    }

    public void SetTargetsActive(bool active)
    {
        foreach (WeaponModuleTestTarget target in _targets)
            if (target != null) target.gameObject.SetActive(active);
    }

    private bool AnyTargetActive()
        => _targets.Any(target => target != null && target.gameObject.activeSelf);

    private void TrackLastHit(SwordHit hit)
    {
        if (hit.Target is WeaponModuleTestTarget target)
            _lastHitDamage = target.LastDamage.Amount;
    }

    private void OnGUI()
    {
        if (!_ready)
            return;

        // SwordSlashEffectGameplayTest と同じ、ラベルだけの左上パネルにする。
        // 手動操作はキーボードショートカットで行い、ここには状態だけを表示する。
        GUILayout.BeginArea(new Rect(16, 16, 760, 220), GUI.skin.box);
        GUILayout.Label("#164 REVENGE GAMEPLAY / F1-F8: segment / Tab: TriggerHold/Swing / R: reset targets");
        GUILayout.Label("[: previous ]: next Space: replay Enter: all L: loop Pause: pause Backspace: release");
        GUILayout.Label("U: Revenge / J: Drain / Z/X/C: HP 100/30/10% / T: targets / G: sword / P: restart / F9: snapshot");
        float nextDamage = _baseDamage;
        foreach (RevengeModule revenge in Host.Modules.OfType<RevengeModule>())
            revenge.ModifyDamage(ref nextDamage);
        string lastHit = _lastHitDamage.HasValue ? _lastHitDamage.Value.ToString("0.###") : "none";
        GUILayout.Label($"phase={Manager?.Phase} HP={Manager?.Hp:0.###}/{Manager?.MaxHp:0.###}"
            + $" modules={Host.Modules.Count} nextSwingDamage={nextDamage:0.###} lastHitDamage={lastHit}");
        string effectStatus = _effectPlayer == null
            ? "missing"
            : $"{_lastEffectKind} swing={_lastEffectSwingId}"
                + $" events(E1/E2)={_normalEffectEvents}/{_enhancedEffectEvents}"
                + $" pool(E1/E2)={_effectPlayer.InstanceCount}/{_effectPlayer.EnhancedInstanceCount}"
                + $" playing={_effectPlayer.PlayingCount}";
        GUILayout.Label("slash=" + effectStatus);
        GUILayout.Label(_player.Snapshot());
        int objects = SwordSandboxUtility.CountSceneObjects();
        GUILayout.Label("hits=" + string.Join(",", _targets.Select(target => target.HitCount))
            + $" sceneObjects={objects} runtimeDelta={objects - _initialSceneObjectCount} verification={Result}");
        GUILayout.EndArea();
    }

    public string Snapshot()
    {
        return $"phase={Manager?.Phase} hp={Manager?.Hp:0.###}/{Manager?.MaxHp:0.###}"
            + $" modules={Host.Modules.Count} objects={SwordSandboxUtility.CountSceneObjects()}"
            + $" slash={_lastEffectKind}/{_normalEffectEvents}/{_enhancedEffectEvents}"
            + " targets=" + string.Join(" | ", _targets.Select(t => t.Snapshot()));
    }

    public IEnumerator SetHpRatio(float ratio, bool manual = false)
    {
        Require(Manager != null && Manager.MaxHp > 0f, "HP system available");
        // 自動検証は本番の被弾/回復APIを使う。無敵時間0.5秒を越えてから合わせる。
        yield return new WaitForSeconds(0.55f);
        if (manual && (Manager == null || Manager.Phase != GamePhase.InStage))
            yield break;
        Require(Manager != null && Manager.Phase == GamePhase.InStage, "set HP requires InStage");
        // 100 * 0.3f の丸めで「30ちょうど」が30.0000019になるのを避ける。
        // SandboxのHP入力だけ小数第3位に合わせ、実際のHP変更は本番APIに任せる。
        float desired = (float)Math.Round((double)Manager.MaxHp * Mathf.Clamp01(ratio), 3);
        float difference = desired - Manager.Hp;
        if (difference < 0f) Manager.ReportPlayerDamaged(-difference);
        else if (difference > 0f) Manager.RequestHeal(difference);
        Require(Mathf.Abs(Manager.Hp - desired) < 0.001f, "set HP " + ratio);
    }

    public void SetHpForManualCheck(float ratio)
    {
        if (_verification != null || _manualSession != null
            || Manager == null || Manager.Phase != GamePhase.InStage)
            return;
#if UNITY_EDITOR
        if (_hpSystem == null)
        {
            Debug.LogWarning("[RevengeTest] HpSystem が見つからないため、手動HP変更を適用できません。", this);
            return;
        }

        float desired = _hpSystem.MaxHp * Mathf.Clamp01(ratio);
        _hpSystem.SetHpForSandbox(desired);
        Debug.Log($"[RevengeTest] Manual HP set to {_hpSystem.Hp:0.###}/{_hpSystem.MaxHp:0.###}", this);
#endif
    }

    public void RestartForManualCheck()
    {
        if (_verification != null || _manualSession != null || Manager == null)
            return;
        if (Manager.Phase != GamePhase.InStage && Manager.Phase != GamePhase.GameOver
            && Manager.Phase != GamePhase.Title)
            return;
        _manualSession = StartCoroutine(RestartManually());
    }

    private IEnumerator RestartManually()
    {
        try { yield return RestartSession(); }
        finally { _manualSession = null; }
    }

    private IEnumerator RestartSession()
    {
        if (Manager.Phase == GamePhase.InStage)
            yield return SetHpRatio(0f);
        // InStageから直接Titleには戻れない。既存のGameOver経路を使う。
        if (Manager.Phase == GamePhase.GameOver)
            Manager.RequestReturnToTitle();
        yield return null;
        Require(Manager.Phase == GamePhase.Title && Host.Modules.Count == 0,
            "Title clears modules");
        Manager.RequestStartGame();
        yield return null;
        Require(Manager.Phase == GamePhase.InStage && Host.Modules.Count == 0,
            "session restart");
    }

    public void BeginVerification()
    {
        if (_verification != null)
            throw new InvalidOperationException("Revenge verification is already running.");
        Require(_manualSession == null, "wait for manual session restart");
        Require(Manager != null && Manager.Phase == GamePhase.InStage, "InStage");
        Require(Host.Modules.Count == 0, "begin with no modules");
        _healOnNextHit = false;
        _checkingHits = false;
        _healedDuringSwing = false;
        _healedSwingId = null;
        _hitsAfterHealInSameSwing = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
        _evidence.Clear();
        _previousCaptureDeltaTime = Time.captureDeltaTime;
        _previousRunInBackground = Application.runInBackground;
        _previousRandomState = UnityEngine.Random.state;
        Application.runInBackground = true;
        Time.captureDeltaTime = 1f / _player.SampleRate;
        _baseDamage = (float)Field(_sword, "_damage").GetValue(_sword);
        _sword.GetComponent<SwordSwingDetector>().OnSwingStarted += ObserveSwing;
        _sword.OnHitLanded += ObserveHit;
        DrainModule.Activated += ObserveDrain;
        Result = "Running";
        _verification = StartCoroutine(Drive(Verify()));
    }

    private IEnumerator Drive(IEnumerator root)
    {
        // 入れ子コルーチンの例外も拾い、完了/失敗を必ずファイルに返す。
        var steps = new Stack<IEnumerator>();
        _verificationSteps = steps;
        steps.Push(root);
        while (steps.Count > 0)
        {
            object current = null;
            bool moved = false;
            string failure = null;
            try
            {
                moved = steps.Peek().MoveNext();
                if (moved) current = steps.Peek().Current;
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
            }
            if (failure != null)
            {
                DisposeVerificationSteps();
                Finish("FAIL: " + failure);
                yield break;
            }
            if (!moved) (steps.Pop() as IDisposable)?.Dispose();
            else if (current is IEnumerator nested) steps.Push(nested);
            else yield return current;
        }
        Finish("PASS");
    }

    private IEnumerator Verify()
    {
        Require(_catalog != null && _upgrade != null && _drain != null, "scene asset references");
        Require(_catalog.all.Contains(_upgrade), "catalog contains Revenge");
        Require(_upgrade.target == WeaponKind.Sword && _upgrade.socketName == "grip",
            "Sword/grip data");
        Require(_upgrade.modulePrefab.GetComponent<RevengeModule>() != null, "prefab component");
        Require(_upgrade.modulePrefab.GetComponentInChildren<Renderer>() == null
            && _upgrade.modulePrefab.GetComponentInChildren<MeshFilter>() == null,
            "prefab has no module-owned visual");

        yield return SetHpRatio(0.1f);
        yield return Attack("no module / low HP", _baseDamage);
        ApplyUpgrade(_upgrade);
        Require(Host.Modules.Count == 1, "one Revenge");
        var revenge = (RevengeModule)Host.Modules[0];
        Require(revenge.transform.parent == _sword.transform.Find("grip"), "grip attachment");
        Require(revenge.transform.localPosition == Vector3.zero
            && Quaternion.Angle(revenge.transform.localRotation, Quaternion.identity) < 0.001f,
            "socket-relative pose");
        Require(Mathf.Approximately((float)Field(revenge, "_hpThresholdRatio").GetValue(revenge), 0.3f)
            && Mathf.Approximately((float)Field(revenge, "_damageMultiplier").GetValue(revenge), 1.5f),
            "Inspector defaults");
        int stableObjects = SwordSandboxUtility.CountSceneObjects();

        yield return SetHpRatio(0.31f);
        yield return Attack("HP 31%", _baseDamage);
        yield return SetHpRatio(0.3f);
        yield return Attack("HP exactly 30%", _baseDamage * 1.5f);
        yield return SetHpRatio(0.1f);
        yield return Attack("HP 10%", _baseDamage * 1.5f);
        yield return SetHpRatio(0.3001f);
        yield return Attack("recovery above threshold", _baseDamage);

        yield return SetHpRatio(0.1f);
        _healOnNextHit = true;
        _healedDuringSwing = false;
        _healedSwingId = null;
        _hitsAfterHealInSameSwing = 0;
        yield return Attack("heal during swing keeps current swing damage", _baseDamage * 1.5f);
        Require(_healedDuringSwing && Manager.Hp > Manager.MaxHp * 0.3f, "mid-swing recovery");
        Require(_hitsAfterHealInSameSwing > 0, "hit after recovery in the SAME swing");
        Record($"mid-swing recovery swing={_healedSwingId} hitsAfterHeal={_hitsAfterHealInSameSwing}");
        yield return Attack("next swing after recovery", _baseDamage);

        ApplyUpgrade(_upgrade);
        ApplyUpgrade(_upgrade);
        Require(Host.Modules.Count == 1 && Host.Modules[0] == revenge, "duplicates keep one instance");
        yield return SetHpRatio(0.3f);
        yield return Attack("duplicate acquisition stays 1.5x", _baseDamage * 1.5f);

        try
        {
            Field(revenge, "_hpThresholdRatio").SetValue(revenge, 0.5f);
            Field(revenge, "_damageMultiplier").SetValue(revenge, 2f);
            yield return SetHpRatio(0.4f);
            yield return Attack("Inspector 50% / 2x", _baseDamage * 2f);
        }
        finally
        {
            if (revenge != null)
            {
                Field(revenge, "_hpThresholdRatio").SetValue(revenge, 0.3f);
                Field(revenge, "_damageMultiplier").SetValue(revenge, 1.5f);
            }
        }

        _sword.gameObject.SetActive(false);
        yield return null;
        _sword.gameObject.SetActive(true);
        yield return SetHpRatio(0.1f);
        yield return Attack("disable / enable / replay", _baseDamage * 1.5f);
        Require(SwordSandboxUtility.CountSceneObjects() == stableObjects, "no object growth");

        ApplyUpgrade(_drain);
        Require(Host.Modules.Count == 2, "Drain and Revenge coexist");
        var drain = Host.Modules.OfType<DrainModule>().Single();
        float chance = (float)Field(drain, "_activationChance").GetValue(drain);
        bool[] buildsCombo = _targets.Select(target => target.BuildsCombo).ToArray();
        UnityEngine.Random.InitState(164);
        try
        {
            // DrainはBuildsComboの敵にだけ作用する。共有テンプレートは変更せず、
            // この検証中の標的とモジュールの実行時インスタンスだけ条件を揃える。
            for (int i = 0; i < _targets.Length; i++)
                Field(_targets[i], "_buildsCombo").SetValue(_targets[i], true);
            Field(drain, "_activationChance").SetValue(drain, 1f);
            _drainActivations = 0;
            _checkingHits = true;
            _hitError = null;
            _observedHits = 0;
            yield return SetHpRatio(0.3f);
            float hpBefore = Manager.Hp;
            BeginEffectObservation(expectedEnhanced: true);
            yield return PlayOneSegment();
            try
            {
                Require(_hitError == null && _observedHits > 0, "coexisting hit damage: " + _hitError);
                RequireEffectObservation("coexisting hit effect");
            }
            finally
            {
                _checkingEffects = false;
            }
            Require(_drainActivations > 0 && Manager.Hp > hpBefore, "Drain really healed");
            Record("coexistence activations=" + _drainActivations + " " + Snapshot());
        }
        finally
        {
            _checkingHits = false;
            if (drain != null) Field(drain, "_activationChance").SetValue(drain, chance);
            for (int i = 0; i < _targets.Length; i++)
                if (_targets[i] != null)
                    Field(_targets[i], "_buildsCombo").SetValue(_targets[i], buildsCombo[i]);
        }

        yield return RestartSession();
        ApplyUpgrade(_upgrade);
        Require(Host.Modules.Count == 1, "reattach after reset");
        yield return SetHpRatio(0.1f);
        yield return Attack("reattach / repeat", _baseDamage * 1.5f);

        // Sandboxの安全策だけ、実行時GM参照を一時的に外して直接フックを確認。
        var hpField = Field(Manager, "_hpSystem");
        object hpSystem = hpField.GetValue(Manager);
        hpField.SetValue(Manager, null);
        try
        {
            float damage = _baseDamage;
            ((RevengeModule)Host.Modules[0]).ModifyDamage(ref damage);
            Require(damage == _baseDamage, "MaxHp zero fallback");
        }
        finally { hpField.SetValue(Manager, hpSystem); }

        PropertyInfo instance = typeof(GameManager).GetProperty("Instance",
            BindingFlags.Public | BindingFlags.Static);
        GameManager manager = Manager;
        instance.SetValue(null, null);
        try
        {
            float damage = _baseDamage;
            ((RevengeModule)Host.Modules[0]).ModifyDamage(ref damage);
            Require(damage == _baseDamage, "no GameManager fallback");
        }
        finally { instance.SetValue(null, manager); }
        Record("fallbacks verified; " + Snapshot());
    }

    private IEnumerator Attack(string label, float expected)
    {
        _expectedDamage = expected;
        _hitError = null;
        _observedHits = 0;
        _checkingHits = _healOnNextHit;
        BeginEffectObservation(expected > _baseDamage + 0.001f);
        try { yield return PlayOneSegment(); }
        finally
        {
            _checkingHits = false;
            _healOnNextHit = false;
            _checkingEffects = false;
        }
        Require(_observedHits > 0, label + ": actual sword reaches target");
        Require(_hitError == null, label + ": " + _hitError);
        RequireEffectObservation(label + ": slash effect");
        Record(label + " damage=" + expected + " hits=" + _observedHits
            + $" slash={(_expectedEnhancedEffect ? "E-2" : "E-1")}"
            + $" events={_verificationNormalEffects}/{_verificationEnhancedEffects}");
    }

    private IEnumerator PlayOneSegment()
    {
        _player.Release();
        ResetTargets();
        yield return new WaitForSeconds(0.3f);
        Require(_player.SwingSegments.Count > VerificationSwingIndex,
            $"recorded Swing#{VerificationSwingIndex + 1} available");
        _player.PlaySegment(RecordingSegmentKind.Swing, VerificationSwingIndex);
        float deadline = Time.realtimeSinceStartup + 30f;
        while (_player.State != ControllerRecordingPlayer.PlaybackState.Holding)
        {
            Require(Time.realtimeSinceStartup < deadline, "recorded segment timeout");
            yield return null;
        }
        _player.Release();
        yield return null;
    }

    private void ObserveSwing(SwordSwing swing)
    {
        if (_checkingHits)
            _expectedDamage = _baseDamage * (Manager.Hp <= Manager.MaxHp * 0.3f ? 1.5f : 1f);
    }

    private void ObserveHit(SwordHit hit)
    {
        if (!(hit.Target is WeaponModuleTestTarget target))
            return;
        _observedHits++;
        if (Mathf.Abs(target.LastDamage.Amount - _expectedDamage) > 0.001f)
            _hitError = $"expected={_expectedDamage} actual={target.LastDamage.Amount} swing={hit.SwingId}";
        if (_healedSwingId == hit.SwingId)
        {
            _hitsAfterHealInSameSwing++;
            if (Mathf.Abs(target.LastDamage.Amount - _baseDamage * 1.5f) > 0.001f)
                _hitError = $"same swing after heal: expected={_baseDamage * 1.5f}"
                    + $" actual={target.LastDamage.Amount} swing={hit.SwingId}";
        }
        if (_healOnNextHit)
        {
            _healOnNextHit = false;
            Manager.RequestHeal(Manager.MaxHp);
            _healedDuringSwing = true;
            _healedSwingId = hit.SwingId;
        }
    }

    private void ObserveDrain(float amount) => _drainActivations++;

    private void ObserveNormalEffect(SwordHit hit, NormalSlashEffect effect)
    {
        _normalEffectEvents++;
        _lastEffectKind = "E-1";
        _lastEffectSwingId = hit.SwingId;
        if (!_checkingEffects)
            return;

        _verificationNormalEffects++;
        if (_expectedEnhancedEffect)
            _effectError = $"swing={hit.SwingId} expected E-2 but played E-1";
    }

    private void ObserveEnhancedEffect(SwordHit hit, EnhancedSlashEffect effect)
    {
        _enhancedEffectEvents++;
        _lastEffectKind = "E-2";
        _lastEffectSwingId = hit.SwingId;
        if (!_checkingEffects)
            return;

        _verificationEnhancedEffects++;
        if (!_expectedEnhancedEffect)
            _effectError = $"swing={hit.SwingId} expected E-1 but played E-2";
    }

    private void BeginEffectObservation(bool expectedEnhanced)
    {
        _expectedEnhancedEffect = expectedEnhanced;
        _effectError = null;
        _verificationNormalEffects = 0;
        _verificationEnhancedEffects = 0;
        _checkingEffects = true;
    }

    private void RequireEffectObservation(string label)
    {
        Require(_effectPlayer != null, label + ": SwordSlashEffectPlayer");
        Require(_effectPlayer.InstanceCount == 3 && _effectPlayer.EnhancedInstanceCount == 3,
            label + ": pooled E1/E2 instances");
        Require(_verificationNormalEffects + _verificationEnhancedEffects > 0,
            label + ": no slash effect event");
        Require(_effectError == null, label + ": " + _effectError);
        if (_expectedEnhancedEffect)
            Require(_verificationEnhancedEffects > 0, label + ": E-2 event");
        else
            Require(_verificationNormalEffects > 0, label + ": E-1 event");
    }

    private void Record(string message)
    {
        _evidence.Add(message);
        Debug.Log("[RevengeTest] " + message, this);
    }

    private static FieldInfo Field(object target, string name)
        => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Missing test field " + name);

    private void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
    }

    private void Finish(string result)
    {
        if (_sword != null)
        {
            var detector = _sword.GetComponent<SwordSwingDetector>();
            if (detector != null) detector.OnSwingStarted -= ObserveSwing;
            _sword.OnHitLanded -= ObserveHit;
        }
        DrainModule.Activated -= ObserveDrain;
        try
        {
            if (_player != null) _player.Release();
        }
        finally
        {
            Time.captureDeltaTime = _previousCaptureDeltaTime;
            Application.runInBackground = _previousRunInBackground;
            UnityEngine.Random.state = _previousRandomState;
            _verification = null;
            _verificationSteps = null;
            _healOnNextHit = false;
            _checkingHits = false;
            Result = result;
            _evidence.Add(result);
            AgentVerifyResult.Write(ResultPath, _evidence);
            Debug.Log("[RevengeTest] " + result, this);
        }
    }

    private void DisposeVerificationSteps()
    {
        if (_verificationSteps == null)
            return;
        while (_verificationSteps.Count > 0)
        {
            try { (_verificationSteps.Pop() as IDisposable)?.Dispose(); }
            catch (Exception exception) { Debug.LogWarning("[RevengeTest] cleanup: " + exception, this); }
        }
    }

    private void OnDisable()
    {
        if (_manualSession != null) StopCoroutine(_manualSession);
        _manualSession = null;
        if (_sword != null)
        {
            _sword.OnHitLanded -= TrackLastHit;
            _effectPlayer = _sword.GetComponent<SwordSlashEffectPlayer>();
        }
        if (_effectPlayer != null)
        {
            _effectPlayer.EffectPlayed -= ObserveNormalEffect;
            _effectPlayer.EnhancedEffectPlayed -= ObserveEnhancedEffect;
        }
        if (_verification != null)
        {
            StopCoroutine(_verification);
            DisposeVerificationSteps();
            Finish("FAIL: verification interrupted");
        }
    }

    // 共通AgentVerifyヘルパーがこのcheckoutに無いため、Sandbox内に限定した出力口。
    private static class AgentVerifyResult
    {
        public static void Write(string path, IEnumerable<string> evidence)
            => File.WriteAllLines(path, evidence);
    }
}
