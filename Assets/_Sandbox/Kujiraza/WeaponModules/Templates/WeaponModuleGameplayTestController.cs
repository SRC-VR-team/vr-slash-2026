using System.Text;
using UnityEngine;

/// <summary>
/// GunWeapon の実ゲーム経路を観察する Sandbox 専用コントローラー。
/// SwordWeapon のモジュール経路は未接続のため、このテンプレートの検証対象外。
/// 複数 Collider は同じ WeaponModuleTestTarget の子に置き、GunWeapon の攻撃スコープ内重複除外を確認する。
/// </summary>
public sealed class WeaponModuleGameplayTestController : MonoBehaviour
{
    [SerializeField] private UpgradeData _upgrade;
    [SerializeField] private WeaponModuleHost _moduleHost;
    [SerializeField] private WeaponModuleTestTarget[] _targets;
    [SerializeField] private GameObject _weaponObject;
    [SerializeField] private bool _startGameOnPlay = true;

    private int _initialSceneObjectCount;

    private void Start()
    {
        _initialSceneObjectCount = CountSceneObjects();
        if (_startGameOnPlay && GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.Title)
        {
            GameManager.Instance.RequestStartGame();
        }

        LogSnapshot("READY");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.U)) ApplyUpgrade();
        if (Input.GetKeyDown(KeyCode.R)) ResetTargets();
        if (Input.GetKeyDown(KeyCode.T)) SetTargetsActive(!AnyTargetActive());
        if (Input.GetKeyDown(KeyCode.G)) SetWeaponActive(_weaponObject == null || !_weaponObject.activeSelf);
        if (Input.GetKeyDown(KeyCode.P)) ToggleTitleAndStage();
        if (Input.GetKeyDown(KeyCode.F9)) LogSnapshot("SNAPSHOT");
    }

    /// <summary>同じ UpgradeData を繰り返し渡すと WeaponModuleHost の Stack 経路を通る。</summary>
    public void ApplyUpgrade()
    {
        if (GameManager.Instance == null || _upgrade == null)
        {
            Debug.LogWarning("[WeaponModuleTemplate] GameManager または UpgradeData が未設定です。", this);
            return;
        }

        GameManager.Instance.RequestUpgrade(_upgrade);
        LogSnapshot("UPGRADE_APPLIED");
    }

    public void ResetTargets()
    {
        if (_targets != null)
        {
            foreach (WeaponModuleTestTarget target in _targets)
            {
                if (target != null) target.ResetTarget();
            }
        }

        LogSnapshot("TARGETS_RESET");
    }

    public void SetTargetsActive(bool active)
    {
        if (_targets != null)
        {
            foreach (WeaponModuleTestTarget target in _targets)
            {
                if (target != null) target.gameObject.SetActive(active);
            }
        }

        LogSnapshot($"TARGETS_ACTIVE={active}");
    }

    public void SetWeaponActive(bool active)
    {
        if (_weaponObject != null) _weaponObject.SetActive(active);
        LogSnapshot($"WEAPON_ACTIVE={active}");
    }

    public void ToggleTitleAndStage()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogWarning("[WeaponModuleTemplate] GameManager がありません。", this);
            return;
        }

        if (GameManager.Instance.Phase == GamePhase.Title)
        {
            GameManager.Instance.RequestStartGame();
        }
        else
        {
            GameManager.Instance.RequestReturnToTitle();
        }

        LogSnapshot("PHASE_REQUESTED");
    }

    public string Snapshot()
    {
        int sceneObjects = CountSceneObjects();
        var builder = new StringBuilder();
        builder.Append("phase=");
        builder.Append(GameManager.Instance != null ? GameManager.Instance.Phase.ToString() : "NoGameManager");
        builder.Append(" modules=").Append(ModuleSummary());
        builder.Append(" targetsActive=").Append(AnyTargetActive());
        builder.Append(" weaponActive=").Append(_weaponObject != null && _weaponObject.activeSelf);
        builder.Append(" sceneObjects=").Append(sceneObjects);
        builder.Append(" runtimeDelta=").Append(sceneObjects - _initialSceneObjectCount);

        if (_targets != null)
        {
            foreach (WeaponModuleTestTarget target in _targets)
            {
                if (target != null) builder.Append(" | ").Append(target.Snapshot());
            }
        }

        return builder.ToString();
    }

    public void LogSnapshot(string label = "SNAPSHOT")
    {
        Debug.Log($"[WeaponModuleTemplate] {label} {Snapshot()}", this);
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
        foreach (WeaponModuleTestTarget target in _targets)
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
}
