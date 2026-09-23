using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public sealed class LaserModuleGameplayTestController : MonoBehaviour
{
    [SerializeField]
    private UpgradeData _laserUpgrade;

    [SerializeField]
    private GunWeapon _gun;

    [SerializeField]
    private WeaponModuleHost _moduleHost;

    [SerializeField]
    private Transform _muzzle;

    [SerializeField]
    private Transform _rangeRoot;

    [SerializeField]
    private LaserModuleGameplayTarget[] _targets;

    [SerializeField]
    private bool _startGameOnPlay = true;

    private GUIStyle _panelStyle;
    private GUIStyle _titleStyle;
    private GUIStyle _lineStyle;

    public IReadOnlyList<LaserModuleGameplayTarget> Targets => _targets;

    private IEnumerator Start()
    {
        Application.runInBackground = true;
        yield return null;

        AlignRangeToMuzzle();

        if (_startGameOnPlay && GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.Title)
        {
            Debug.Log("[LaserGameplayTest] Title -> RequestStartGame()", this);
            GameManager.Instance.RequestStartGame();
        }

        yield return null;
        Debug.Log($"[LaserGameplayTest] READY {Snapshot()}", this);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.U))
        {
            ApplyLaserUpgrade();
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            ResetTargets();
        }

        if (Input.GetKeyDown(KeyCode.T))
        {
            SetTargetsActive(!TargetsActive());
        }

        if (Input.GetKeyDown(KeyCode.G))
        {
            SetGunActive(_gun == null || !_gun.gameObject.activeSelf);
        }

        if (Input.GetKeyDown(KeyCode.S))
        {
            StopEffects();
        }

        if (Input.GetKeyDown(KeyCode.A))
        {
            AlignRangeToMuzzle();
        }

        if (Input.GetKeyDown(KeyCode.F9))
        {
            Debug.Log($"[LaserGameplayTest] SNAPSHOT {Snapshot()}", this);
        }
    }

    public void ApplyLaserUpgrade()
    {
        if (GameManager.Instance == null || _laserUpgrade == null)
        {
            Debug.LogError("[LaserGameplayTest] GameManager または Laser.asset が見つかりません。", this);
            return;
        }

        GameManager.Instance.RequestUpgrade(_laserUpgrade);
        Debug.Log($"[LaserGameplayTest] RequestUpgrade(Laser) -> modules={ModuleSummary()}", this);
    }

    public void ResetTargets()
    {
        if (_targets == null)
        {
            return;
        }

        foreach (LaserModuleGameplayTarget target in _targets)
        {
            if (target != null)
            {
                target.ResetTarget();
            }
        }

        Debug.Log("[LaserGameplayTest] Targets reset", this);
    }

    public void SetTargetsActive(bool active)
    {
        if (_targets != null)
        {
            foreach (LaserModuleGameplayTarget target in _targets)
            {
                if (target != null)
                {
                    target.gameObject.SetActive(active);
                }
            }
        }

        Debug.Log($"[LaserGameplayTest] Targets active={active}", this);
    }

    public void SetGunActive(bool active)
    {
        if (_gun != null)
        {
            _gun.gameObject.SetActive(active);
        }

        Debug.Log($"[LaserGameplayTest] Gun active={active}", this);
    }

    public void StopEffects()
    {
        int stopped = 0;
        MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour is ILaserShotEffect effect)
            {
                effect.Stop();
                stopped++;
            }
        }

        Debug.Log($"[LaserGameplayTest] Stop effects={stopped}", this);
    }

    public void AlignRangeToMuzzle()
    {
        if (_muzzle == null || _rangeRoot == null)
        {
            return;
        }

        _rangeRoot.SetPositionAndRotation(_muzzle.position, _muzzle.rotation);
        Physics.SyncTransforms();
        Debug.Log(
            $"[LaserGameplayTest] Range aligned origin={_muzzle.position:F3} direction={_muzzle.forward:F3}",
            this
        );
    }

    public string Snapshot()
    {
        var builder = new StringBuilder();
        builder.Append("phase=");
        builder.Append(GameManager.Instance != null ? GameManager.Instance.Phase.ToString() : "NoGameManager");
        builder.Append(" modules=");
        builder.Append(ModuleSummary());
        builder.Append(" targetsActive=");
        builder.Append(TargetsActive());
        builder.Append(" gunActive=");
        builder.Append(_gun != null && _gun.gameObject.activeSelf);
        builder.Append(" laserRangeCases=12m(beyond default),18m(within 20m),22m(outside 20m)");

        if (_targets != null)
        {
            foreach (LaserModuleGameplayTarget target in _targets)
            {
                if (target != null)
                {
                    builder.Append(" | ");
                    builder.Append(target.Snapshot());
                }
            }
        }

        builder.Append(" effects=");
        builder.Append(EffectCount());
        builder.Append(" generatedRenderers=");
        builder.Append(GeneratedRendererCount());
        return builder.ToString();
    }

    private string ModuleSummary()
    {
        if (_moduleHost == null || _moduleHost.Modules.Count == 0)
        {
            return "none";
        }

        var builder = new StringBuilder();
        for (int i = 0; i < _moduleHost.Modules.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(',');
            }

            builder.Append(_moduleHost.Modules[i].GetType().Name);
        }

        return builder.ToString();
    }

    private bool TargetsActive()
    {
        if (_targets == null || _targets.Length == 0)
        {
            return false;
        }

        foreach (LaserModuleGameplayTarget target in _targets)
        {
            if (target != null && target.gameObject.activeSelf)
            {
                return true;
            }
        }

        return false;
    }

    private static int EffectCount()
    {
        int count = 0;
        MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour is ILaserShotEffect)
            {
                count++;
            }
        }

        return count;
    }

    private static int GeneratedRendererCount()
    {
        int count = 0;
        Renderer[] renderers = Resources.FindObjectsOfTypeAll<Renderer>();
        foreach (Renderer renderer in renderers)
        {
            if (
                renderer.gameObject.scene.IsValid()
                && renderer.gameObject.hideFlags == HideFlags.HideAndDontSave
            )
            {
                count++;
            }
        }

        return count;
    }

    private void OnGUI()
    {
        EnsureGuiStyles();
        GUILayout.BeginArea(new Rect(18f, 18f, 510f, 390f), _panelStyle);
        GUILayout.Label("LASER GAMEPLAY / 20m RANGE TEST", _titleStyle);
        GUILayout.Label("Left Click: Fire via PlayerInput", _lineStyle);
        GUILayout.Label("U: Apply Laser.asset via RequestUpgrade", _lineStyle);
        GUILayout.Label("R: Reset targets   T: Toggle targets", _lineStyle);
        GUILayout.Label("G: Toggle gun   S: Stop E-7   A: Realign", _lineStyle);
        GUILayout.Label("Range: Target 2=12m (past default), Target 3=18m (inside), Target 4=22m (outside)", _lineStyle);
        GUILayout.Label("Toggle other targets off to isolate a range case; Target 1 tests duplicate colliders.", _lineStyle);
        GUILayout.Space(8f);
        GUILayout.Label($"Phase: {(GameManager.Instance != null ? GameManager.Instance.Phase : GamePhase.Title)}", _lineStyle);
        GUILayout.Label($"Modules: {ModuleSummary()}", _lineStyle);
        GUILayout.Label($"E-7 instances: {EffectCount()} / generated renderers: {GeneratedRendererCount()}", _lineStyle);

        if (_targets != null)
        {
            foreach (LaserModuleGameplayTarget target in _targets)
            {
                if (target != null)
                {
                    GUILayout.Label(target.Snapshot(), _lineStyle);
                }
            }
        }

        GUILayout.EndArea();
    }

    private void EnsureGuiStyles()
    {
        if (_panelStyle != null)
        {
            return;
        }

        Texture2D background = new Texture2D(1, 1);
        background.SetPixel(0, 0, new Color(0.015f, 0.025f, 0.05f, 0.9f));
        background.Apply();

        _panelStyle = new GUIStyle(GUI.skin.box)
        {
            padding = new RectOffset(14, 14, 12, 12),
            normal = { background = background }
        };
        _titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 22,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.3f, 0.9f, 1f) }
        };
        _lineStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            normal = { textColor = Color.white }
        };
    }
}
