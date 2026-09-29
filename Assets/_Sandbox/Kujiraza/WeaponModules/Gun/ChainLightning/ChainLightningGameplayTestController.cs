using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Chain Lightning (#169) の Sandbox 検証コントローラー。
/// 射撃は PlayerInput 経由の実入力を読み、モジュール装着は GameManager.RequestUpgrade の本番経路だけを使う。
/// GunWeapon.Fire を直接呼ぶ偽装射撃や、切断したモジュール mock は使わない。
/// </summary>
public sealed class ChainLightningGameplayTestController : MonoBehaviour
{
    [SerializeField]
    private UpgradeData _chainUpgrade; // Chain.asset（本番タスクで作成予定）

    [SerializeField]
    private UpgradeData _otherUpgrade; // 同時装着確認用の他銃モジュール（Laser.asset 等）

    [SerializeField]
    private GunWeapon _gun;

    [SerializeField]
    private WeaponModuleHost _moduleHost;

    [SerializeField]
    private ChainLightningGameplayTarget[] _targets;

    [SerializeField]
    private bool _startGameOnPlay = true;

    private int _initialSceneObjectCount;
    private int _chainApplyCount;
    private int _otherApplyCount;
    private readonly Dictionary<int, Vector3> _densePositions = new Dictionary<int, Vector3>();
    private TargetLayout _layout = TargetLayout.Dense;

    private GUIStyle _titleStyle;
    private GUIStyle _lineStyle;

    // ---- 自動検証用：シミュレーション射撃とエフェクト観測 ----
    private PlayerInput _input;
    private bool _simActive;
    private int _simFramesTarget;
    private int _simFramesElapsed;

    private static readonly System.Reflection.PropertyInfo FireHeldProperty =
        typeof(PlayerInput).GetProperty(nameof(PlayerInput.FireHeld));
    private static readonly System.Reflection.PropertyInfo FirePressedProperty =
        typeof(PlayerInput).GetProperty(nameof(PlayerInput.FirePressed));
    private static readonly System.Reflection.FieldInfo OverheatField =
        typeof(GunWeapon).GetField(
            "_percentageOfOverHeat",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
        );
    private static readonly System.Reflection.FieldInfo LineRenderersField =
        typeof(ChainLightningEffect).GetField(
            "coreLines",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
        );

    /// <summary>
    /// 配置レイアウト。Dense は既存の密集配置（6体上限）、Sparse は半径2mの内外と連鎖の途切れ、
    /// Isolated は伝播候補ゼロの確認に使う。位置は Target の Index（1〜8）で引く。
    /// </summary>
    private enum TargetLayout
    {
        Dense,
        Sparse,
        Isolated,
    }

    // 初撃用は常に射線上。マズル(0,1.2,0)から +Z の射線がこの位置の的へ当たる。
    private static readonly Vector3 OnRayPosition = new Vector3(0f, 1.2f, 2.5f);

    // 初撃点は (0,1.2,2.3)。T2 は1.8mで届き、T3 は T2 の着弾点から2.1mで届かない。
    // T4 は初撃点から2.5m離れており、T2 の着弾点からだけ1.8mで届く。
    private static Vector3 SparsePosition(int index)
    {
        switch (index)
        {
            case 1:
                return OnRayPosition;
            case 2:
                return new Vector3(2f, 1.2f, 2.5f);
            case 3:
                return new Vector3(2f, 1.2f, 4.6f);
            case 4:
                return new Vector3(2f, 3.2f, 2.5f);
            default:
                return ParkedPosition(index);
        }
    }

    // 伝播候補にならない遠隔位置。配置切り替えで使わない的をここへ退避する。
    private static Vector3 ParkedPosition(int index) => new Vector3(index * 2f, -50f, 0f);

    public IReadOnlyList<ChainLightningGameplayTarget> Targets => _targets;

    private void Awake()
    {
        if (_targets == null)
        {
            return;
        }

        foreach (ChainLightningGameplayTarget target in _targets)
        {
            if (target != null)
            {
                _densePositions[target.Index] = target.transform.position;
            }
        }
    }

    private IEnumerator Start()
    {
        Application.runInBackground = true;
        ResolveInput();
        _initialSceneObjectCount = CountSceneObjects();
        yield return null;

        if (
            _startGameOnPlay
            && GameManager.Instance != null
            && GameManager.Instance.Phase == GamePhase.Title
        )
        {
            Debug.Log("[ChainGameplay] Title -> RequestStartGame()", this);
            GameManager.Instance.RequestStartGame();
        }

        yield return null;
        LogSnapshot("READY");
    }

    private void Update()
    {
        if (_simActive) StepSimulatedFire();
        if (Input.GetKeyDown(KeyCode.U)) ApplyChainUpgrade();
        if (Input.GetKeyDown(KeyCode.O)) ApplyOtherUpgrade();
        if (Input.GetKeyDown(KeyCode.R)) ResetTargets();
        if (Input.GetKeyDown(KeyCode.T)) SetTargetsActive(!AnyTargetActive());
        if (Input.GetKeyDown(KeyCode.G)) SetGunActive(_gun == null || !_gun.gameObject.activeSelf);
        if (Input.GetKeyDown(KeyCode.L)) CycleLayout();
        if (Input.GetKeyDown(KeyCode.P)) ToggleTitleAndStage();
        if (Input.GetKeyDown(KeyCode.F9)) LogSnapshot("SNAPSHOT");
    }

    private void LateUpdate()
    {
        if (_simActive) FinishSimulatedFireIfDone();
    }

    /// <summary>
    /// シミュレーション射撃。PlayerInput の private setter に値を注入し、PlayerInput.Update が
    /// 上書きしないようシミュレーション中だけ入力コンポーネントを無効化する。
    /// GunWeapon は実 PlayerInput のプロパティを読む本番経路のまま。OS 実コントローラ相当の検証ではない。
    /// </summary>
    public string SimulateFireHold(int frames)
    {
        ResolveInput();
        if (_input == null || _gun == null)
        {
            Debug.LogWarning("[ChainGameplay] PlayerInput または GunWeapon がありません。", this);
            return "no input / gun";
        }

        _simActive = true;
        _simFramesTarget = Mathf.Max(1, frames);
        _simFramesElapsed = 0;
        _input.enabled = false;
        FireHeldProperty.SetValue(_input, true);
        FirePressedProperty.SetValue(_input, true);
        Debug.Log($"[ChainGameplay] SimulateFireHold frames={_simFramesTarget}", this);
        return $"sim fire armed ({_simFramesTarget} frames)";
    }

    /// <summary>シミュレーション中の毎フレーム更新。初回フレームだけ FirePressed を立てる。</summary>
    private void StepSimulatedFire()
    {
        if (_simFramesElapsed == 0)
        {
            FireHeldProperty.SetValue(_input, true);
            FirePressedProperty.SetValue(_input, true);
        }
        else
        {
            FireHeldProperty.SetValue(_input, true);
            FirePressedProperty.SetValue(_input, false);
        }

        _simFramesElapsed++;
    }

    /// <summary>指定フレーム数ぶん押しっぱなしにしたら、入力を戻して終了する。</summary>
    private void FinishSimulatedFireIfDone()
    {
        if (_simFramesElapsed < _simFramesTarget)
        {
            return;
        }

        FireHeldProperty.SetValue(_input, false);
        FirePressedProperty.SetValue(_input, false);
        _input.enabled = true;
        _simActive = false;
        LogSnapshot("SIM_FIRE_END");
    }

    /// <summary>過熱率を指定値に近づける（ハーネス専用。実射撃で閾値を跨いで Stop を観測する）。</summary>
    public string SetOverheatNear(float value)
    {
        if (_gun == null)
        {
            return "no gun";
        }

        float clamped = Mathf.Clamp01(value);
        OverheatField.SetValue(_gun, clamped);
        LogSnapshot($"OVERHEAT_NEAR={clamped:0.###}");
        return $"overheat set {clamped:0.###}";
    }

    /// <summary>
    /// 1ショット撃って、そのフレーム内に再生中のセグメント数・両端座標をピーク測定し、
    /// 自然消滅までのフレーム数をログする。評価用（eval から呼ぶ）。
    /// </summary>
    public string StartSingleShotProbe(int frames)
    {
        string armed = SimulateFireHold(frames);
        if (!armed.StartsWith("sim fire armed"))
        {
            return armed;
        }

        StartCoroutine(CaptureEffectPeak());
        return "single-shot probe started";
    }

    /// <summary>
    /// 過熱を跨いで撃ち続け、過熱到達フレームと回復フレームに EffectSnapshot を記録する。
    /// 過熱中は E0 が非再生かつヒットが増えないことを確認する。
    /// </summary>
    public string StartOverheatProbe()
    {
        string armed = SimulateFireHold(60000);
        if (!armed.StartsWith("sim fire armed"))
        {
            return armed;
        }

        StartCoroutine(OverheatProbeCoroutine());
        return "overheat probe started";
    }

    private System.Collections.IEnumerator OverheatProbeCoroutine()
    {
        int frame = 0;
        bool sawOverheat = false;
        int lastHitTotal = -1;
        while (frame < 6000)
        {
            yield return null;
            frame++;

            float percent = ReadOverheat();
            int hits = SumTargetHits();
            if (!sawOverheat && percent >= 1f)
            {
                sawOverheat = true;
                Debug.Log(
                    $"[ChainGameplay] OVERHEAT_HIT frame={frame} percent={percent:0.###} hits={hits} {EffectSnapshot()}",
                    this
                );
            }
            else if (sawOverheat && percent < 1f)
            {
                Debug.Log(
                    $"[ChainGameplay] OVERHEAT_RECOVERED frame={frame} percent={percent:0.###} hits={hits} hitsSinceOverheat={hits - lastHitTotal} {EffectSnapshot()}",
                    this
                );
                break;
            }

            if (sawOverheat)
            {
                lastHitTotal = hits;
            }
        }

        Debug.Log(
            $"[ChainGameplay] OVERHEAT_PROBE_END frame={frame} sawOverheat={sawOverheat} {EffectSnapshot()}",
            this
        );
    }

    private float ReadOverheat()
    {
        if (_gun == null || OverheatField == null)
        {
            return 0f;
        }

        return (float)OverheatField.GetValue(_gun);
    }

    private int SumTargetHits()
    {
        if (_targets == null)
        {
            return 0;
        }

        int total = 0;
        foreach (ChainLightningGameplayTarget target in _targets)
        {
            if (target != null)
            {
                total += target.HitCount;
            }
        }

        return total;
    }

    private System.Collections.IEnumerator CaptureEffectPeak()
    {
        yield return null; // 入力注入を GunWeapon に反映させる
        yield return null; // 発射確定後のフレーム
        Debug.Log($"[ChainGameplay] PEAK {EffectSnapshot()}", this);

        int frames = 0;
        while (frames < 120)
        {
            yield return null;
            frames++;
            if (!IsAnyEffectPlaying())
            {
                break;
            }
        }

        Debug.Log($"[ChainGameplay] NATURAL_STOP frames={frames} {EffectSnapshot()}", this);
        yield return null;
        Debug.Log($"[ChainGameplay] AFTER {Snapshot()}", this);
    }

    private static bool IsAnyEffectPlaying()
    {
        ChainLightningEffect[] effects = Resources.FindObjectsOfTypeAll<ChainLightningEffect>();
        foreach (ChainLightningEffect effect in effects)
        {
            if (effect != null && effect.IsPlaying)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 隠し GameObject を含む実エフェクトの状態スナップショット。
    /// Resources.FindObjectsOfTypeAll で ChainLightningEffect を数え、再生中セグメントの
    /// 両端座標（LineRenderer の先頭/末尾 = from/to）を返す。
    /// </summary>
    public string EffectSnapshot()
    {
        var builder = new StringBuilder();
        ChainLightningEffect[] effects = Resources.FindObjectsOfTypeAll<ChainLightningEffect>();
        builder.Append("chainEffects=").Append(effects.Length);

        int runtimeEffects = 0;
        GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
        if (all != null)
        {
            foreach (GameObject go in all)
            {
                if (
                    go != null
                    && go.name != null
                    && go.name.StartsWith("Chain Lightning Effect (Runtime)")
                )
                {
                    runtimeEffects++;
                }
            }
        }

        builder.Append(" runtimeGOs=").Append(runtimeEffects);

        if (_gun != null && OverheatField != null)
        {
            object percent = OverheatField.GetValue(_gun);
            builder.Append(" overheat=").Append(((float)percent).ToString("0.###"));
        }

        for (int i = 0; i < effects.Length; i++)
        {
            ChainLightningEffect effect = effects[i];
            builder.Append(" | E").Append(i);
            builder.Append(" playing=").Append(effect.IsPlaying);
            builder.Append(" active=").Append(CountActiveSegments(effect));
            AppendActiveSegmentEndpoints(builder, effect);
        }

        return builder.ToString();
    }

    private static int CountActiveSegments(ChainLightningEffect effect)
    {
        int count = effect.ActiveSegmentCount;
        int active = 0;
        for (int i = 0; i < count; i++)
        {
            if (effect.IsSegmentPlaying(i))
            {
                active++;
            }
        }

        return active;
    }

    private static void AppendActiveSegmentEndpoints(
        StringBuilder builder,
        ChainLightningEffect effect
    )
    {
        if (LineRenderersField == null)
        {
            return;
        }

        var renderers = LineRenderersField.GetValue(effect) as System.Array;
        if (renderers == null || renderers.Length == 0)
        {
            return;
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            if (!effect.IsSegmentPlaying(i))
            {
                continue;
            }

            var line = renderers.GetValue(i) as LineRenderer;
            if (line == null || line.positionCount < 2)
            {
                continue;
            }

            Vector3 from = line.GetPosition(0);
            Vector3 to = line.GetPosition(line.positionCount - 1);
            builder
                .Append(" seg").Append(i)
                .Append(":(").Append(FormatVector(from))
                .Append(")->(").Append(FormatVector(to)).Append(')');
        }
    }

    private static string FormatVector(Vector3 v) => $"{v.x:0.##},{v.y:0.##},{v.z:0.##}";

    private void ResolveInput()
    {
        if (_input == null)
        {
            _input = FindObjectOfType<PlayerInput>();
        }
    }

    /// <summary>Chain.asset を RequestUpgrade 経由で装着する。繰り返すと WeaponModuleHost の OnStack 経路。</summary>
    public void ApplyChainUpgrade()
    {
        if (GameManager.Instance == null || _chainUpgrade == null)
        {
            Debug.LogWarning("[ChainGameplay] GameManager または Chain.asset が未設定です。", this);
            return;
        }

        _chainApplyCount++;
        GameManager.Instance.RequestUpgrade(_chainUpgrade);
        LogSnapshot("UPGRADE_CHAIN");
    }

    /// <summary>他銃モジュールを同じ RequestUpgrade 経路で同時装着する。</summary>
    public void ApplyOtherUpgrade()
    {
        if (GameManager.Instance == null || _otherUpgrade == null)
        {
            Debug.LogWarning("[ChainGameplay] 他モジュールの UpgradeData が未設定です。", this);
            return;
        }

        _otherApplyCount++;
        GameManager.Instance.RequestUpgrade(_otherUpgrade);
        LogSnapshot("UPGRADE_OTHER");
    }

    public void ResetTargets()
    {
        if (_targets != null)
        {
            foreach (ChainLightningGameplayTarget target in _targets)
            {
                if (target != null) target.ResetTarget();
            }
        }

        LogSnapshot("TARGETS_RESET");
    }

    /// <summary>密集 → 散開 → 単独 の順に切り替える。切り替え時に命中数・HP・Shocked をリセットする。</summary>
    private void CycleLayout()
    {
        switch (_layout)
        {
            case TargetLayout.Dense:
                ApplyLayout(TargetLayout.Sparse);
                break;

            case TargetLayout.Sparse:
                ApplyLayout(TargetLayout.Isolated);
                break;

            default:
                ApplyLayout(TargetLayout.Dense);
                break;
        }
    }

    /// <summary>レイアウト名（Dense / Sparse / Isolated）で切り替える。eval からの自動検証用。</summary>
    public string SetLayout(string name)
    {
        if (!System.Enum.TryParse(name, true, out TargetLayout layout))
        {
            return $"unknown layout: {name}";
        }

        ApplyLayout(layout);
        return $"layout={layout}";
    }

    private void ApplyLayout(TargetLayout layout)
    {
        if (_targets != null)
        {
            foreach (ChainLightningGameplayTarget target in _targets)
            {
                if (target == null)
                {
                    continue;
                }

                target.transform.position = LayoutPosition(layout, target.Index);
                target.ResetTarget();
            }
        }

        _layout = layout;
        LogSnapshot($"LAYOUT={layout}");
    }

    private Vector3 LayoutPosition(TargetLayout layout, int index)
    {
        switch (layout)
        {
            case TargetLayout.Sparse:
                return SparsePosition(index);

            case TargetLayout.Isolated:
                return index == 1 ? OnRayPosition : ParkedPosition(index);

            default:
                return _densePositions.TryGetValue(index, out Vector3 dense)
                    ? dense
                    : OnRayPosition;
        }
    }

    public void SetTargetsActive(bool active)
    {
        if (_targets != null)
        {
            foreach (ChainLightningGameplayTarget target in _targets)
            {
                if (target != null) target.gameObject.SetActive(active);
            }
        }

        LogSnapshot($"TARGETS_ACTIVE={active}");
    }

    public void SetGunActive(bool active)
    {
        if (_gun != null) _gun.gameObject.SetActive(active);
        LogSnapshot($"GUN_ACTIVE={active}");
    }

    /// <summary>
    /// PhaseManager の正規遷移だけを実行する。InStage → Title の直接遷移は遷移表に無いため
    /// 実行せず、GameOver → Title の正規経路を案内する。
    /// </summary>
    public void ToggleTitleAndStage()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogWarning("[ChainGameplay] GameManager がありません。", this);
            return;
        }

        switch (GameManager.Instance.Phase)
        {
            case GamePhase.Title:
                Debug.Log("[ChainGameplay] Title -> RequestStartGame()", this);
                GameManager.Instance.RequestStartGame();
                LogSnapshot("PHASE_STARTED");
                break;

            case GamePhase.GameOver:
            case GamePhase.Passthrough:
                Debug.Log("[ChainGameplay] Phase -> RequestReturnToTitle()", this);
                GameManager.Instance.RequestReturnToTitle();
                LogSnapshot("PHASE_RETURN_TO_TITLE");
                break;

            default:
                Debug.LogWarning(
                    "[ChainGameplay] InStage から Title への直接遷移は PhaseManager にありません。"
                        + " GameOver -> Title の正規経路で確認してください。",
                    this
                );
                LogSnapshot("PHASE_NO_TRANSITION");
                break;
        }
    }

    public string Snapshot()
    {
        int sceneObjects = CountSceneObjects();
        var builder = new StringBuilder();
        builder.Append("phase=");
        builder.Append(GameManager.Instance != null ? GameManager.Instance.Phase.ToString() : "NoGameManager");
        builder.Append(" modules=").Append(ModuleSummary());
        builder.Append(" gunActive=").Append(_gun != null && _gun.gameObject.activeSelf);
        builder.Append(" combo=").Append(GameManager.Instance != null ? GameManager.Instance.Combo : 0);
        builder.Append(" chainApply=").Append(_chainApplyCount);
        builder.Append(" otherApply=").Append(_otherApplyCount);
        builder.Append(" targetsActive=").Append(AnyTargetActive());
        builder.Append(" layout=").Append(_layout);
        builder.Append(" sceneObjects=").Append(sceneObjects);
        builder.Append(" runtimeDelta=").Append(sceneObjects - _initialSceneObjectCount);

        if (_targets != null)
        {
            foreach (ChainLightningGameplayTarget target in _targets)
            {
                if (target != null) builder.Append(" | ").Append(target.Snapshot());
            }
        }

        return builder.ToString();
    }

    public void LogSnapshot(string label)
    {
        Debug.Log($"[ChainGameplay] {label} {Snapshot()}", this);
    }

    private string ModuleSummary()
    {
        if (_moduleHost == null || _moduleHost.Modules.Count == 0) return "none";

        var builder = new StringBuilder();
        for (int i = 0; i < _moduleHost.Modules.Count; i++)
        {
            if (i > 0) builder.Append(',');
            IWeaponModule module = _moduleHost.Modules[i];
            builder.Append(module != null ? module.GetType().Name : "null");
        }

        return builder.ToString();
    }

    private bool AnyTargetActive()
    {
        if (_targets == null) return false;
        foreach (ChainLightningGameplayTarget target in _targets)
        {
            if (target != null && target.gameObject.activeSelf) return true;
        }

        return false;
    }

    private static int CountSceneObjects()
    {
        int count = 0;
        GameObject[] objects = Resources.FindObjectsOfTypeAll<GameObject>();
        foreach (GameObject candidate in objects)
        {
            if (candidate.scene.IsValid() && candidate.hideFlags == HideFlags.None) count++;
        }

        return count;
    }

    private void OnGUI()
    {
        EnsureGuiStyles();
        GUILayout.BeginArea(new Rect(18f, 18f, 560f, 420f), GUI.skin.box);
        GUILayout.Label("CHAIN LIGHTNING GAMEPLAY / 6 BODY CAP", _titleStyle);
        GUILayout.Label("Left Click: Fire via PlayerInput (no direct Fire call)", _lineStyle);
        GUILayout.Label("U: Apply Chain.asset   O: Apply other gun module", _lineStyle);
        GUILayout.Label("R: Reset targets   T: Toggle targets   G: Toggle gun", _lineStyle);
        GUILayout.Label("L: Layout Dense -> Sparse -> Isolated", _lineStyle);
        GUILayout.Label("P: Phase (Title->Stage / GameOver->Title)   F9: Snapshot log", _lineStyle);
        GUILayout.Label("Layout: primary + 7 candidates within 2m -> 1+6 hit, spare 0.", _lineStyle);
        GUILayout.Label("Sparse: 1.8m hit / 2.1m miss / 2nd hop only. Isolated: no candidate.", _lineStyle);
        GUILayout.Space(8f);
        GUILayout.Label(
            $"Layout: {_layout}  Phase: {(GameManager.Instance != null ? GameManager.Instance.Phase : GamePhase.Title)}"
                + $"  Modules: {ModuleSummary()}  Combo: {(GameManager.Instance != null ? GameManager.Instance.Combo : 0)}",
            _lineStyle
        );
        GUILayout.Label(
            $"Chain applied: {_chainApplyCount}  Other applied: {_otherApplyCount}  Runtime delta: {CountSceneObjects() - _initialSceneObjectCount}",
            _lineStyle
        );

        if (_targets != null)
        {
            foreach (ChainLightningGameplayTarget target in _targets)
            {
                if (target != null) GUILayout.Label(target.Snapshot(), _lineStyle);
            }
        }

        GUILayout.EndArea();
    }

    private void EnsureGuiStyles()
    {
        if (_titleStyle != null) return;

        _titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 20,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.55f, 0.85f, 1f) }
        };
        _lineStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            normal = { textColor = Color.white }
        };
    }
}
