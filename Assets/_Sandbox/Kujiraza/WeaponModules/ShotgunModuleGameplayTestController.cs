using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[DefaultExecutionOrder(1000)]
public sealed class ShotgunModuleGameplayTestController : MonoBehaviour
{
    [SerializeField] private UpgradeData _shotgunUpgrade;
    [SerializeField] private GunWeapon _gun;
    [SerializeField] private WeaponModuleHost _host;
    [SerializeField] private Transform _muzzle;
    [SerializeField] private Transform _rangeRoot;
    [SerializeField] private WeaponModuleTestTarget[] _targets;
    [SerializeField] private bool _useFixedSeedForVerification = true;
    [SerializeField] private int _verificationSeed = 168;

    private bool _previousRunInBackground;
    private ShotgunSpreadVisualization _spreadVisualization;
    private int[] _lastObservedTargetHitCounts;
    private readonly List<Vector3> _observedHitPoints = new List<Vector3>();
    private Camera _viewCamera;
    private Vector3 _defaultCameraPosition;
    private Quaternion _defaultCameraRotation;
    private bool _useSpreadCamera;

    public UpgradeData ShotgunUpgrade => _shotgunUpgrade;
    public GunWeapon Gun => _gun;
    public WeaponModuleHost Host => _host;
    public Transform Muzzle => _muzzle;
    public Transform RangeRoot => _rangeRoot;
    public WeaponModuleTestTarget[] Targets => _targets;
    public bool UseFixedSeedForVerification => _useFixedSeedForVerification;
    public int VerificationSeed => _verificationSeed;

    private IEnumerator Start()
    {
        _spreadVisualization = FindAnyObjectByType<ShotgunSpreadVisualization>();
        _lastObservedTargetHitCounts = new int[_targets.Length];
        _viewCamera = Camera.allCameras.OrderByDescending(camera => camera.depth).FirstOrDefault();
        if (_viewCamera != null)
        {
            _defaultCameraPosition = _viewCamera.transform.position;
            _defaultCameraRotation = _viewCamera.transform.rotation;
        }
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        yield return null;
        AlignRange();
        GameManager.Instance.RequestStartGame();
        Debug.Log("[ShotgunGameplayTest] READY " + Snapshot(), this);
    }

    private void OnDestroy() => Application.runInBackground = _previousRunInBackground;

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.U)) ApplyShotgun();
        if (Input.GetKeyDown(KeyCode.R)) ResetTargets();
        if (Input.GetKeyDown(KeyCode.A)) AlignRange();
        if (Input.GetKeyDown(KeyCode.V) && _spreadVisualization != null) _spreadVisualization.ToggleVisibility();
        if (Input.GetKeyDown(KeyCode.C)) ToggleSpreadCamera();
        if (Input.GetKeyDown(KeyCode.N)) ToggleFixedSeed();
        if (Input.GetKeyDown(KeyCode.P))
        {
            if (GameManager.Instance.Phase == GamePhase.Title) GameManager.Instance.RequestStartGame();
            else ReturnToTitle();
        }
        if (Input.GetKeyDown(KeyCode.F9)) Debug.Log("[ShotgunGameplayTest] " + Snapshot(), this);
    }

    private void LateUpdate()
    {
        if (_useSpreadCamera)
            PlaceSpreadCamera();
        // GunWeapon は次フレームの Update で撃つため、ここで初期化すると手動射撃も毎回同じ散布になる。
        if (_useFixedSeedForVerification)
            Random.InitState(_verificationSeed);

        bool changed = false;
        for (int i = 0; i < _targets.Length; i++)
        {
            WeaponModuleTestTarget target = _targets[i];
            int count = target != null ? target.HitCount : 0;
            if (count <= _lastObservedTargetHitCounts[i])
                continue;
            // 表示するのは今フレームの射撃分だけ。前の射撃の着弾点は捨てる。
            if (!changed)
                _observedHitPoints.Clear();
            for (int hitIndex = _lastObservedTargetHitCounts[i]; hitIndex < count; hitIndex++)
                _observedHitPoints.Add(target.HitPoints[hitIndex]);
            _lastObservedTargetHitCounts[i] = count;
            changed = true;
        }
        if (!changed)
            return;
        if (_spreadVisualization != null)
            _spreadVisualization.ShowActualImpacts(_observedHitPoints);
    }

    private void ToggleFixedSeed()
    {
        _useFixedSeedForVerification = !_useFixedSeedForVerification;
        // 固定シードの続きの系列を使い回さないよう、解除時は時刻で初期化し直す。
        if (!_useFixedSeedForVerification)
            Random.InitState(System.Environment.TickCount);
    }

    // 横からだと15度の円錐が細い束に潰れて見えるため、銃口の後ろから着弾面を正面に見る。
    private void ToggleSpreadCamera()
    {
        if (_viewCamera == null)
            return;
        _useSpreadCamera = !_useSpreadCamera;
        if (!_useSpreadCamera)
            _viewCamera.transform.SetPositionAndRotation(_defaultCameraPosition, _defaultCameraRotation);
    }

    private void PlaceSpreadCamera()
    {
        Vector3 position = _muzzle.position - _muzzle.forward * 1.2f + _muzzle.up * 0.45f;
        Vector3 lookTarget = _muzzle.position + _muzzle.forward * 4f;
        _viewCamera.transform.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(lookTarget - position, _muzzle.up));
    }

    public void ApplyShotgun() => GameManager.Instance.RequestUpgrade(_shotgunUpgrade);

    public void ReturnToTitle()
    {
        if (GameManager.Instance.Phase == GamePhase.InStage)
            GameManager.Instance.ReportPlayerDamaged(GameManager.Instance.MaxHp);
        GameManager.Instance.RequestReturnToTitle();
    }

    public void ResetTargets()
    {
        foreach (WeaponModuleTestTarget target in _targets)
        {
            if (target != null)
                target.ResetTarget();
        }
        System.Array.Clear(_lastObservedTargetHitCounts, 0, _lastObservedTargetHitCounts.Length);
        _observedHitPoints.Clear();
        if (_spreadVisualization != null)
            _spreadVisualization.ClearActualImpacts();
    }

    public void AlignRange()
    {
        _rangeRoot.SetPositionAndRotation(_muzzle.position, _muzzle.rotation);
        Physics.SyncTransforms();
    }

    public string Snapshot()
    {
        return $"phase={GameManager.Instance.Phase} combo={GameManager.Instance.Combo} "
            + $"modules=[{string.Join(",", _host.Modules.Select(module => module.GetType().Name))}] "
            + string.Join(" | ", _targets.Select(target => target.name + ":" + target.Snapshot()));
    }

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(16, 16, 650, 280), GUI.skin.box);
        GUILayout.Label("#168 SHOTGUN GAMEPLAY / Left click: PlayerInput fire");
        GUILayout.Label("U: Shotgun / R: Reset targets / A: Align / P: Title-InStage / F9: Snapshot");
        GUILayout.Label($"N: Toggle fixed seed for manual shots and verification (currently {(_useFixedSeedForVerification ? "ON" : "OFF")})");
        GUILayout.Label("V: Toggle spread view / bright rays: actual hits / gray rays: reference only");
        GUILayout.Label($"C: Toggle camera behind muzzle (currently {(_useSpreadCamera ? "ON" : "OFF")})");
        GUILayout.Label($"Phase={GameManager.Instance?.Phase} combo={GameManager.Instance?.Combo}");
        foreach (WeaponModuleTestTarget target in _targets)
            GUILayout.Label($"{target.name}: HP={target.Hp:0.##} hits={target.HitCount}");
        GUILayout.EndArea();
    }
}
