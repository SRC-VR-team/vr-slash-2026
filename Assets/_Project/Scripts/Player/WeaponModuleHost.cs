using System.Collections.Generic;
using UnityEngine;

public class WeaponModuleHost : MonoBehaviour, IWeaponHost
{
    private readonly List<IWeaponModule> _modules = new List<IWeaponModule>();
    public IReadOnlyList<IWeaponModule> Modules => _modules;

    private readonly List<UpgradeData> _datas = new List<UpgradeData>();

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
        UpgradeSystem.OnUpgradeApplied += HandleUpgradeApplied;
    }

    private void OnDisable()
    {
        UpgradeSystem.OnUpgradeApplied -= HandleUpgradeApplied;
    }

    /// <summary>
    /// Gun,Swordオブジェクトがある直下にモジュールを付けたい場所のTransformを置く。
    /// </summary>
    /// <param name="data"></param>
    private void HandleUpgradeApplied(UpgradeData data)
    {
        if (data == null || data.target != Kind || _datas.Contains(data))
            return;
        Transform parentTrasform = gameObject.transform.Find(data.socketName);
        if (parentTrasform == null || data.modulePrefab == null)
            return;
        GameObject moduleObject = Instantiate(data.modulePrefab, parentTrasform);
        IWeaponModule module = moduleObject.GetComponent<IWeaponModule>();
        if (module == null)
        {
            Destroy(moduleObject);
            return;
        }

        _modules.Add(module);
        _datas.Add(data);

        module.OnAttach(this);
    }
}
