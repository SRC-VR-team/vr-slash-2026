using System.Collections.Generic;
using UnityEngine;

public class WeaponModuleHost : MonoBehaviour, IWeaponHost
{
    private sealed class ModuleEntry
    {
        public UpgradeData Data;
        public GameObject Instance;
        public IWeaponModule Module;
        public int StackCount;
    }

    private readonly List<IWeaponModule> _modules = new List<IWeaponModule>();
    public IReadOnlyList<IWeaponModule> Modules => _modules;

    private readonly List<ModuleEntry> _entries = new List<ModuleEntry>();

    [SerializeField]
    private WeaponKind _kind;
    public WeaponKind Kind
    {
        get { return _kind; }
    }

    public Transform Transform
    {
        get { return transform; }
    }

    private void OnEnable()
    {
        UpgradeSystem.OnUpgradeApplied -= HandleUpgradeApplied;
        UpgradeSystem.OnUpgradeApplied += HandleUpgradeApplied;
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;

        if (GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.Title)
        {
            ResetModules();
        }
    }

    private void OnDisable()
    {
        UpgradeSystem.OnUpgradeApplied -= HandleUpgradeApplied;
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>
    /// Gun,Swordオブジェクトがある直下にモジュールを付けたい場所のTransformを置く。
    /// </summary>
    /// <param name="data"></param>
    private void HandleUpgradeApplied(UpgradeData data)
    {
        if (data == null || data.target != Kind)
            return;

        ModuleEntry existing = FindEntry(data);
        if (existing != null)
        {
            existing.StackCount++;
            existing.Module.OnStack(existing.StackCount);
            return;
        }

        Transform parentTrasform = FindSocket(data.socketName);
        if (parentTrasform == null || data.modulePrefab == null)
            return;

        // 同じソケットを共有する異なるモジュールも、それぞれ1個ずつ生成して併用する。
        GameObject moduleObject = Instantiate(data.modulePrefab, parentTrasform);
        moduleObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        IWeaponModule module = moduleObject.GetComponent<IWeaponModule>();
        if (module == null)
        {
            Destroy(moduleObject);
            return;
        }

        _entries.Add(
            new ModuleEntry
            {
                Data = data,
                Instance = moduleObject,
                Module = module,
                StackCount = 1,
            }
        );
        _modules.Add(module);
        module.OnAttach(this);
    }

    private Transform FindSocket(string socketName)
    {
        if (string.IsNullOrEmpty(socketName))
        {
            return null;
        }

        return transform.Find(socketName);
    }

    private ModuleEntry FindEntry(UpgradeData data)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Data == data)
            {
                return _entries[i];
            }
        }

        return null;
    }

    private void HandlePhaseChanged(GamePhase previous, GamePhase next)
    {
        if (next == GamePhase.Title || (previous == GamePhase.Title && next == GamePhase.InStage))
        {
            ResetModules();
        }
    }

    private void ResetModules()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Instance != null)
            {
                Destroy(_entries[i].Instance);
            }
        }

        _entries.Clear();
        _modules.Clear();
    }
}
