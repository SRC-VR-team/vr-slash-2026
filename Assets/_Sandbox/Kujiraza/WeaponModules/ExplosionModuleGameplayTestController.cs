using System.Collections;
using System.Linq;
using UnityEngine;

/// <summary>#162専用。射撃はPlayerRigのPlayerInput（左クリック/トリガー）を使う。</summary>
[DefaultExecutionOrder(1000)]
public sealed class ExplosionModuleGameplayTestController : MonoBehaviour
{
    [SerializeField] private UpgradeData _explosionUpgrade;
    [SerializeField] private UpgradeData _laserUpgrade;
    [SerializeField] private GunWeapon _gun;
    [SerializeField] private WeaponModuleHost _host;
    [SerializeField] private Transform _muzzle;
    [SerializeField] private Transform _rangeRoot;
    [SerializeField] private WeaponModuleTestTarget[] _targets;

    private bool _wasHeld;
    private bool _previousRunInBackground;
    private string _lastEffectPositions = "none";
    public int PeakEffects { get; private set; }
    public int PeakLayers { get; private set; }
    public WeaponModuleTestTarget[] Targets => _targets;

    private IEnumerator Start()
    {
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        yield return null;
        AlignRange();
        GameManager.Instance.RequestStartGame();
        Debug.Log("[ExplosionGameplayTest] READY " + Snapshot(), this);
    }

    private void OnDestroy() => Application.runInBackground = _previousRunInBackground;

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.U)) ApplyExplosion();
        if (Input.GetKeyDown(KeyCode.L)) ApplyLaser();
        if (Input.GetKeyDown(KeyCode.R)) ResetTargets();
        if (Input.GetKeyDown(KeyCode.A)) AlignRange();
        if (Input.GetKeyDown(KeyCode.G)) _gun.gameObject.SetActive(!_gun.gameObject.activeSelf);
        if (Input.GetKeyDown(KeyCode.P))
        {
            if (GameManager.Instance.Phase == GamePhase.Title) GameManager.Instance.RequestStartGame();
            else ReturnToTitle();
        }
        if (Input.GetKeyDown(KeyCode.F9)) Debug.Log("[ExplosionGameplayTest] " + Snapshot(), this);

        var effects = Effects();
        PeakEffects = Mathf.Max(PeakEffects, effects.Length);
        PeakLayers = Mathf.Max(PeakLayers, effects.Sum(e => e.GetComponentsInChildren<Renderer>(true).Length));
        if (effects.Any(e => e.IsPlaying))
            _lastEffectPositions = string.Join(",", effects.Where(e => e.IsPlaying).Select(e => e.transform.position.ToString("F3")));
        bool held = Input.GetMouseButton(0);
        if (_wasHeld && !held) Debug.Log("[ExplosionGameplayTest] RELEASE " + Snapshot(), this);
        _wasHeld = held;
    }

    public void ApplyExplosion() => GameManager.Instance.RequestUpgrade(_explosionUpgrade);
    public void ApplyLaser() => GameManager.Instance.RequestUpgrade(_laserUpgrade);

    public void ReturnToTitle()
    {
        // InStageからの直接Title要求は契約上無効。実際の死亡経路を通す。
        if (GameManager.Instance.Phase == GamePhase.InStage)
            GameManager.Instance.ReportPlayerDamaged(GameManager.Instance.MaxHp);
        GameManager.Instance.RequestReturnToTitle();
    }

    public void ResetTargets()
    {
        foreach (var target in _targets) target.ResetTarget();
    }

    public void AlignRange()
    {
        _rangeRoot.SetPositionAndRotation(_muzzle.position, _muzzle.rotation);
        Physics.SyncTransforms();
    }

    private static GunExplosionEffect[] Effects() => Resources.FindObjectsOfTypeAll<GunExplosionEffect>()
        .Where(effect => effect != null
            && effect.gameObject.hideFlags == HideFlags.HideAndDontSave)
        .ToArray();

    public string Snapshot()
    {
        var effects = Effects();
        return $"phase={GameManager.Instance.Phase} combo={GameManager.Instance.Combo} "
            + $"modules=[{string.Join(",", _host.Modules.Select(m => m.GetType().Name))}] "
            + string.Join(" | ", _targets.Select(t => t.name + ":" + t.Snapshot()))
            + $" effects={effects.Length} playing={effects.Count(e => e.IsPlaying)} "
            + $"layers={effects.Sum(e => e.GetComponentsInChildren<Renderer>(true).Length)} "
            + $"peak={PeakEffects}/{PeakLayers} lastEffectPositions={_lastEffectPositions}";
    }

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(16, 16, 650, 260), GUI.skin.box);
        GUILayout.Label("#162 EXPLOSION GAMEPLAY / Left click: PlayerInput fire");
        GUILayout.Label("U: Explosion (repeat = stack) / L: Laser / R: Reset HP / A: Align");
        GUILayout.Label("G: Gun disable/enable / P: Title/InStage (clears modules) / F9: Snapshot");
        GUILayout.Label($"Phase={GameManager.Instance?.Phase} E-5 peak={PeakEffects} layers={PeakLayers}");
        foreach (var target in _targets)
            GUILayout.Label($"{target.name}: HP={target.Hp:0.##} hits={target.HitCount}");
        GUILayout.EndArea();
    }
}
