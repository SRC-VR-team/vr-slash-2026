using System.Linq;
using UnityEngine;

/// <summary>#170専用。射撃はPlayerRigのPlayerInput（左クリック/トリガー）を使う。</summary>
[DefaultExecutionOrder(1000)]
public sealed class HomingModuleGameplayTestController : MonoBehaviour
{
    [SerializeField] private UpgradeData _homingUpgrade;
    [SerializeField] private UpgradeData _laserUpgrade;
    [SerializeField] private GunWeapon _gun;
    [SerializeField] private WeaponModuleHost _host;
    [SerializeField] private Transform _muzzle;
    [SerializeField] private Transform _rangeRoot;
    [SerializeField] private WeaponModuleTestTarget[] _targets;

    public WeaponModuleTestTarget[] Targets => _targets;
    public GunWeapon Gun => _gun;
    public WeaponModuleHost Host => _host;
    public Transform Muzzle => _muzzle;

    private System.Collections.IEnumerator Start()
    {
        yield return null;
        AlignRange();
        if (GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.Title)
            GameManager.Instance.RequestStartGame();
        LogSnapshot("READY");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.U)) ApplyHoming();
        if (Input.GetKeyDown(KeyCode.L)) ApplyLaser();
        if (Input.GetKeyDown(KeyCode.R)) ResetTargets();
        if (Input.GetKeyDown(KeyCode.A)) AlignRange();
        if (Input.GetKeyDown(KeyCode.G)) ToggleGunEnabled();
        if (Input.GetKeyDown(KeyCode.P)) TogglePhase();
        if (Input.GetKeyDown(KeyCode.F9)) LogSnapshot("SNAPSHOT");
    }

    public void ApplyHoming()
    {
        if (GameManager.Instance != null && _homingUpgrade != null)
            GameManager.Instance.RequestUpgrade(_homingUpgrade);
        LogSnapshot("HOMING_APPLIED");
    }

    public void ApplyLaser()
    {
        if (GameManager.Instance != null && _laserUpgrade != null)
            GameManager.Instance.RequestUpgrade(_laserUpgrade);
        LogSnapshot("LASER_APPLIED");
    }

    public void ResetTargets()
    {
        if (_targets != null)
            foreach (WeaponModuleTestTarget target in _targets)
                if (target != null) target.ResetTarget();
        LogSnapshot("TARGETS_RESET");
    }

    public void AlignRange()
    {
        if (_rangeRoot == null || _muzzle == null) return;
        _rangeRoot.SetPositionAndRotation(_muzzle.position, _muzzle.rotation);
        Physics.SyncTransforms();
    }

    public void ToggleGunEnabled()
    {
        if (_gun != null)
            _gun.gameObject.SetActive(!_gun.gameObject.activeSelf);
    }

    public void TogglePhase()
    {
        if (GameManager.Instance == null) return;
        if (GameManager.Instance.Phase == GamePhase.Title)
            GameManager.Instance.RequestStartGame();
        else
        {
            GameManager.Instance.ReportPlayerDamaged(GameManager.Instance.MaxHp);
            GameManager.Instance.RequestReturnToTitle();
        }
        LogSnapshot("PHASE_TOGGLED");
    }

    public string Snapshot()
    {
        int projectiles = Resources.FindObjectsOfTypeAll<HomingProjectile>()
            .Count(p => p != null && p.gameObject.scene.IsValid());
        string modules = _host == null ? "none"
            : string.Join(",", _host.Modules.Select(m => m?.GetType().Name ?? "null"));
        string targets = _targets == null ? "none"
            : string.Join(" | ", _targets.Where(t => t != null).Select(t => t.Snapshot()));
        return $"phase={GameManager.Instance?.Phase} combo={GameManager.Instance?.Combo} "
            + $"modules=[{modules}] homingProjectiles={projectiles} {targets}";
    }

    private void LogSnapshot(string label) =>
        Debug.Log($"[HomingGameplayTest] {label} {Snapshot()}", this);

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(16, 16, 720, 260), GUI.skin.box);
        GUILayout.Label("#170 HOMING / Left click: PlayerInput fire");
        GUILayout.Label("U: Homing / L: Laser / R: Reset HP / A: Align range");
        GUILayout.Label("G: Gun disable/enable / P: Title/InStage / F9: Snapshot");
        foreach (WeaponModuleTestTarget target in _targets ?? System.Array.Empty<WeaponModuleTestTarget>())
            if (target != null) GUILayout.Label($"{target.name}: HP={target.Hp:0.##} hits={target.HitCount}");
        GUILayout.Label($"Phase={GameManager.Instance?.Phase} Homing projectiles={Resources.FindObjectsOfTypeAll<HomingProjectile>().Count(p => p != null && p.gameObject.scene.IsValid())}");
        GUILayout.EndArea();
    }
}
