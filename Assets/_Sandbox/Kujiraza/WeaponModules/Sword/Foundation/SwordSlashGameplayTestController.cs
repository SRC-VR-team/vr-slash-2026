using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// #150 の Sandbox 検証用。ステージを開始し、的を刃の軌道へ合わせ、振り始め・当たり・
/// エフェクトの数を記録する。Sandbox 専用でゲーム本体は使わない。
/// 的は刃元を中心にした弧の上へ置く。刃先はその弧をなぞるので、振りが通ると必ず当たる。
/// </summary>
[DefaultExecutionOrder(1000)]
public sealed class SwordSlashGameplayTestController : MonoBehaviour
{
    [SerializeField]
    private SwordSwingTestDriver _driver;

    [SerializeField]
    private SwordSwingDetector _detector;

    [SerializeField]
    private SwordSlashEffectPlayer _effectPlayer;

    [Header("剣の2点（的の位置を刃の長さに合わせる）")]
    [SerializeField]
    private Transform _bladeRoot;

    [SerializeField]
    private Transform _bladeTip;

    [Header("的")]
    [SerializeField]
    private Transform _rangeRoot;

    [SerializeField]
    private WeaponModuleTestTarget[] _targets;

    [Tooltip("中心（手）から刃先までの距離に対する比。的はここへ置く")]
    [SerializeField, Min(0.05f)]
    private float _targetRadiusRatio = 0.75f;

    [Tooltip("的を並べる角度の間隔（度）")]
    [SerializeField]
    private float _targetSpacingDegrees = 25f;

    [Header("観察")]
    [SerializeField]
    private Camera _viewCamera;

    [Tooltip("船として動かす Transform（PlayerRig のルート）。A1 の検証で使う")]
    [SerializeField]
    private Transform _shipRoot;

    private readonly StringBuilder _report = new StringBuilder();
    private readonly List<float> _sweepLengths = new List<float>();
    private int _swingStartCount;
    private int _swingTickCount;
    private int _maxPlayingEffects;
    private int _maxInstanceCount;
    private int _lastTargetHitTotal;
    private bool _ready;
    private bool _previousRunInBackground;
    private float _shipSpeed;
    private Vector3 _tipAtPreviousLateUpdate;
    private bool _hasTipSample;
    private float _lastFrameMove;

    /// <summary>振り始めのイベント回数。</summary>
    public int SwingStartCount => _swingStartCount;

    /// <summary>振り中のイベント回数（毎フレーム）。</summary>
    public int SwingTickCount => _swingTickCount;

    /// <summary>同時に再生されていたエフェクトの最大数。</summary>
    public int MaxPlayingEffects => _maxPlayingEffects;

    /// <summary>作られたエフェクトのインスタンス数の最大値。3個から増えていなければよい。</summary>
    public int MaxInstanceCount => _maxInstanceCount;

    public SwordSwingTestDriver Driver => _driver;
    public SwordSwingDetector Detector => _detector;
    public SwordSlashEffectPlayer EffectPlayer => _effectPlayer;
    public WeaponModuleTestTarget[] Targets => _targets;
    public Camera ViewCamera => _viewCamera;
    public Transform BladeRoot => _bladeRoot;
    public Transform BladeTip => _bladeTip;

    /// <summary>直近の振り始めの刃（エフェクトが置かれたときの値）。</summary>
    public SwordSwing LastSwing { get; private set; }

    /// <summary>直近の振りで、最初の掃引の長さ（開始フレームの PreviousTipPosition と TipPosition の距離）。</summary>
    public float FirstSweepLength { get; private set; }

    /// <summary>直近の振りで、2フレーム目以降の掃引の平均。</summary>
    public float LaterSweepAverage { get; private set; }

    /// <summary>船の速度（m/s、+Z 方向）。0 なら止まっている。</summary>
    public float ShipSpeed => _shipSpeed;

    /// <summary>
    /// 開始フレームで、掃引の始点が「前フレームの刃先位置」からどれだけ手前にあるか。
    /// 0 なら1フレームぶんしか掃引していない（#150 レビュー指摘 A3 の確認用）。
    /// </summary>
    public float StartSweepGapFromPreviousFrame { get; private set; }

    /// <summary>そのときの直前フレームの刃先の移動距離（比較の基準）。</summary>
    public float StartSweepReferenceMove { get; private set; }

    private IEnumerator Start()
    {
        // Editor が非フォーカスでも Play が止まらないようにする（Shotgun の検証と同じ）。
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;

        // OVRCameraRig / GameManager の初期化を1フレーム待つ。
        yield return null;

        if (GameManager.Instance != null && GameManager.Instance.Phase != GamePhase.InStage)
            GameManager.Instance.RequestStartGame();

        if (_driver != null && _viewCamera != null)
            _driver.SetViewCamera(_viewCamera);
        if (_driver != null && _bladeTip != null)
            _driver.SetBladeTip(_bladeTip);

        // 船が動いても的とエフェクトが一緒に動くよう、範囲を船側へぶら下げる。
        Transform motionReference = _driver != null ? _driver.MotionReference : null;
        if (_rangeRoot != null && motionReference != null)
            _rangeRoot.SetParent(motionReference, true);

        AlignRange();
        _ready = true;
        Debug.Log("[SwordSlashTest] READY " + Snapshot(), this);
    }

    private void OnDestroy()
    {
        Application.runInBackground = _previousRunInBackground;
    }

    private void OnEnable()
    {
        if (_detector != null)
        {
            _detector.OnSwingStarted += HandleSwingStarted;
            _detector.OnSwingTick += HandleSwingTick;
            _detector.OnSwingEnded += HandleSwingEnded;
        }
    }

    private void OnDisable()
    {
        if (_detector != null)
        {
            _detector.OnSwingStarted -= HandleSwingStarted;
            _detector.OnSwingTick -= HandleSwingTick;
            _detector.OnSwingEnded -= HandleSwingEnded;
        }
    }

    private void Update()
    {
        if (!_ready)
            return;

        ApplyShipMotion();

        if (Input.GetKeyDown(KeyCode.Space))
            SwingNow();
        if (Input.GetKeyDown(KeyCode.Alpha1))
            ApplyPattern(SwordSwingTestDriver.SwingPattern.Horizontal);
        if (Input.GetKeyDown(KeyCode.Alpha2))
            ApplyPattern(SwordSwingTestDriver.SwingPattern.Vertical);
        if (Input.GetKeyDown(KeyCode.Alpha3))
            ApplyPattern(SwordSwingTestDriver.SwingPattern.Diagonal);
        if (Input.GetKeyDown(KeyCode.Alpha4))
            ApplyPattern(SwordSwingTestDriver.SwingPattern.Reverse);
        if (Input.GetKeyDown(KeyCode.Alpha5))
            ApplyPattern(SwordSwingTestDriver.SwingPattern.Slow);
        if (Input.GetKeyDown(KeyCode.Alpha6))
            ApplyPattern(SwordSwingTestDriver.SwingPattern.Static);
        if (Input.GetKeyDown(KeyCode.R))
            ResetTargets();
        if (Input.GetKeyDown(KeyCode.A))
            AlignRange();
        if (Input.GetKeyDown(KeyCode.T))
            TogglePhase();
        if (Input.GetKeyDown(KeyCode.F9))
            Debug.Log("[SwordSlashTest] " + Snapshot(), this);
        if (Input.GetKeyDown(KeyCode.L))
            Debug.Log("[SwordSlashTest] " + BuildReport(), this);
        if (Input.GetKeyDown(KeyCode.M))
            SetShipSpeed(_shipSpeed > 0f ? 0f : 5f);
        if (_driver != null)
        {
            if (Input.GetKeyDown(KeyCode.F))
                _driver.SetFreeMode(!_driver.FreeMode);
            if (Input.GetKeyDown(KeyCode.E))
                _driver.SetFreeEdgeFollow(!_driver.FreeEdgeFollow);
            if (Input.GetKeyDown(KeyCode.C))
                _driver.ResetFreePose();
        }
    }

    /// <summary>船を +Z へ一定速度で動かす（A1 の検証用）。カメラも同じだけ動かして画を保つ。</summary>
    public void SetShipSpeed(float speed)
    {
        _shipSpeed = speed;
    }

    private void ApplyShipMotion()
    {
        if (Mathf.Approximately(_shipSpeed, 0f))
            return;

        Vector3 delta = Vector3.forward * (_shipSpeed * Time.deltaTime);
        if (_shipRoot != null)
            _shipRoot.position += delta;
        if (_viewCamera != null)
            _viewCamera.transform.position += delta;
    }

    private void LateUpdate()
    {
        SampleBladeTip();

        if (_effectPlayer != null)
        {
            if (_effectPlayer.InstanceCount > _maxInstanceCount)
                _maxInstanceCount = _effectPlayer.InstanceCount;
            if (_effectPlayer.PlayingCount > _maxPlayingEffects)
                _maxPlayingEffects = _effectPlayer.PlayingCount;
        }

        int total = CurrentTargetHitTotal();
        if (total > _lastTargetHitTotal)
            _lastTargetHitTotal = total;
    }

    /// <summary>振り方を切り替えて1回振る。</summary>
    public void ApplyPattern(SwordSwingTestDriver.SwingPattern pattern)
    {
        if (_driver == null)
            return;

        // 決まった弧で振るので、フリーモードからは抜ける。
        _driver.SetFreeMode(false);
        _driver.SetPattern(pattern);
        AlignRange();
        SwingNow();
    }

    /// <summary>1回振る。</summary>
    public void SwingNow()
    {
        if (_driver == null)
            return;

        _driver.SetFreeMode(false);
        _driver.RequestSwingImmediate();
    }

    /// <summary>的をいまの振り方の軌道へ置き直す。</summary>
    public void AlignRange()
    {
        if (_driver == null || _targets == null || _bladeRoot == null || _bladeTip == null)
            return;

        Vector3 center = _driver.PivotWorldPosition;
        // 剣は手から刃元まで離れているので、刃元ではなく「手から刃先までの距離」を半径の基準にする。
        float tipRadius = Vector3.Distance(_bladeTip.position, center);
        if (tipRadius <= 0.0001f)
            tipRadius = Vector3.Distance(_bladeRoot.position, _bladeTip.position);
        if (tipRadius <= 0.0001f)
            tipRadius = 1f;

        Vector3 bladeDirection = _driver.BladeDirection.normalized;
        Vector3 swingDirection = _driver.SwingDirection.normalized;
        float radius = tipRadius * _targetRadiusRatio;
        float middle = (_targets.Length - 1) * 0.5f;

        for (int i = 0; i < _targets.Length; i++)
        {
            WeaponModuleTestTarget target = _targets[i];
            if (target == null)
                continue;

            float angle = (i - middle) * _targetSpacingDegrees * Mathf.Deg2Rad;
            Vector3 direction = bladeDirection * Mathf.Cos(angle) + swingDirection * Mathf.Sin(angle);
            Vector3 position = center + direction * radius;
            Transform targetTransform = target.transform;
            targetTransform.position = position;
            // 的は刃へ正対させる（刃が面に沿って通る）。
            targetTransform.rotation = Quaternion.LookRotation(-direction, bladeDirection);
        }

        if (_rangeRoot != null)
            _rangeRoot.SetPositionAndRotation(center, Quaternion.identity);

        Physics.SyncTransforms();
    }

    /// <summary>的の HP と当たり回数を戻す。</summary>
    public void ResetTargets()
    {
        if (_targets == null)
            return;

        for (int i = 0; i < _targets.Length; i++)
        {
            if (_targets[i] != null)
                _targets[i].ResetTarget();
        }
        _lastTargetHitTotal = 0;
    }

    /// <summary>振り始め・当たり・エフェクトの記録を消す。</summary>
    public void ResetCounters()
    {
        _swingStartCount = 0;
        _swingTickCount = 0;
        _maxPlayingEffects = 0;
        _maxInstanceCount = _effectPlayer != null ? _effectPlayer.InstanceCount : 0;
        _sweepLengths.Clear();
        FirstSweepLength = 0f;
        LaterSweepAverage = 0f;
    }

    public void TogglePhase()
    {
        if (GameManager.Instance == null)
            return;

        if (GameManager.Instance.Phase == GamePhase.InStage)
        {
            // InStage から Title へは直接戻れない（GameOver / Passthrough 経由）。
            // Shotgun の検証と同じく、HP を0にして GameOver へ落としてから戻す。
            GameManager.Instance.ReportPlayerDamaged(GameManager.Instance.MaxHp);
            GameManager.Instance.RequestReturnToTitle();
        }
        else
        {
            GameManager.Instance.RequestStartGame();
        }
    }

    public string Snapshot()
    {
        var sb = new StringBuilder();
        sb.Append("phase=").Append(GameManager.Instance != null ? GameManager.Instance.Phase.ToString() : "NoGameManager");
        sb.Append(" pattern=").Append(_driver != null ? _driver.Pattern.ToString() : "-");
        if (_driver != null && _driver.FreeMode)
            sb.Append(" free=on edgeFollow=").Append(_driver.FreeEdgeFollow ? "on" : "off");
        sb.Append(" swinging=").Append(_detector != null ? _detector.IsSwinging.ToString() : "-");
        sb.Append(" swings=").Append(_swingStartCount);
        sb.Append(" ticks=").Append(_swingTickCount);
        sb.Append(" effectInstances=").Append(_effectPlayer != null ? _effectPlayer.InstanceCount : -1);
        sb.Append(" effectPlayingMax=").Append(_maxPlayingEffects);
        sb.Append(" instancesMax=").Append(_maxInstanceCount);
        sb.Append(" shipSpeed=").Append(_shipSpeed.ToString("F1"));
        sb.Append(" sweepFirst=").Append(FirstSweepLength.ToString("F3"));
        sb.Append(" sweepLater=").Append(LaterSweepAverage.ToString("F3"));
        AppendTargets(sb);
        return sb.ToString();
    }

    public string BuildReport()
    {
        _report.Clear();
        _report.Append("pattern=").Append(_driver != null ? _driver.Pattern.ToString() : "-");
        _report.Append(" swings=").Append(_swingStartCount);
        _report.Append(" ticks=").Append(_swingTickCount);
        _report.Append(" effectInstances=").Append(_effectPlayer != null ? _effectPlayer.InstanceCount : -1);
        _report.Append(" effectPlayingMax=").Append(_maxPlayingEffects);
        _report.Append(" instancesMax=").Append(_maxInstanceCount);
        _report.Append(" shipSpeed=").Append(_shipSpeed.ToString("F1"));
        _report.Append(" sweepFrames=").Append(_sweepLengths.Count);
        _report.Append(" sweepFirst=").Append(FirstSweepLength.ToString("F3"));
        _report.Append(" sweepLater=").Append(LaterSweepAverage.ToString("F3"));
        _report.Append('\n');
        _report.Append("targets: ");
        AppendTargets(_report);
        return _report.ToString();
    }

    private void AppendTargets(StringBuilder sb)
    {
        if (_targets == null)
            return;

        for (int i = 0; i < _targets.Length; i++)
        {
            WeaponModuleTestTarget target = _targets[i];
            sb.Append(' ');
            if (target == null)
            {
                sb.Append("(null)");
                continue;
            }
            sb.Append(target.name).Append(":").Append(target.HitCount);
        }
    }

    private int CurrentTargetHitTotal()
    {
        if (_targets == null)
            return 0;

        int total = 0;
        for (int i = 0; i < _targets.Length; i++)
        {
            if (_targets[i] != null)
                total += _targets[i].HitCount;
        }
        return total;
    }

    private void HandleSwingStarted(SwordSwing swing)
    {
        _swingStartCount++;
        LastSwing = swing;
        _sweepLengths.Clear();
        FirstSweepLength = 0f;
        LaterSweepAverage = 0f;
        StartSweepGapFromPreviousFrame = 0f;
        StartSweepReferenceMove = 0f;
    }

    private void HandleSwingTick(SwordSwing swing)
    {
        _swingTickCount++;
        _sweepLengths.Add(Vector3.Distance(swing.TipPosition, swing.PreviousTipPosition));
        if (_sweepLengths.Count == 1)
        {
            StartSweepGapFromPreviousFrame = _hasTipSample
                ? Vector3.Distance(swing.PreviousTipPosition, _tipAtPreviousLateUpdate)
                : 0f;
            StartSweepReferenceMove = _lastFrameMove;
        }
    }

    /// <summary>刃先の位置を毎フレーム控えて、直前フレームの移動距離を出しておく。</summary>
    private void SampleBladeTip()
    {
        if (_bladeTip == null)
            return;

        Vector3 tip = _bladeTip.position;
        if (_hasTipSample)
            _lastFrameMove = Vector3.Distance(tip, _tipAtPreviousLateUpdate);
        _tipAtPreviousLateUpdate = tip;
        _hasTipSample = true;
    }

    /// <summary>
    /// 掃引の長さをまとめる。開始フレームの掃引は「しきい値を超え始めたフレームまで戻る」ので、
    /// 2フレーム目以降（1フレームぶん）より長くなる（#150 レビュー指摘 A3 の確認材料）。
    /// </summary>
    private void HandleSwingEnded()
    {
        if (_sweepLengths.Count == 0)
            return;

        FirstSweepLength = _sweepLengths[0];
        if (_sweepLengths.Count == 1)
        {
            LaterSweepAverage = 0f;
            return;
        }

        float sum = 0f;
        for (int i = 1; i < _sweepLengths.Count; i++)
            sum += _sweepLengths[i];
        LaterSweepAverage = sum / (_sweepLengths.Count - 1);
    }

    private void OnGUI()
    {
        if (!_ready)
            return;

        GUILayout.BeginArea(new Rect(16, 16, 760, 220), GUI.skin.box);
        GUILayout.Label("#150 SWORD SLASH GAMEPLAY / Space: swing / 1-6: pattern / R: reset targets / A: align");
        GUILayout.Label("patterns: 1=Horizontal 2=Vertical 3=Diagonal 4=Reverse 5=Slow 6=Static / T: phase / F9: snapshot / L: report / M: ship");
        GUILayout.Label("F: free mode (mouse L-drag: tip follows cursor / wheel: roll edge / E: edge follow / C: reset pose) / Space, 1-6: back to pattern");
        GUILayout.Label(Snapshot());
        GUILayout.EndArea();
    }
}
