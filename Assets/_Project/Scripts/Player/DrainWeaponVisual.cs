using UnityEngine;

[DisallowMultipleComponent]
public sealed class DrainWeaponVisual : MonoBehaviour
{
    [SerializeField] private WeaponModuleHost _host;
    [SerializeField] private Renderer _renderer;
    [SerializeField] private Material _inactiveMaterial;
    [SerializeField] private Material _activeMaterial;

    private bool _active;

    private void OnEnable()
    {
        _active = false;
        if (_renderer != null)
            _renderer.sharedMaterial = _inactiveMaterial;
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (_host == null || _renderer == null)
            return;

        bool active = false;
        foreach (IWeaponModule module in _host.Modules)
        {
            if (module is DrainModule)
            {
                active = true;
                break;
            }
        }

        if (_active == active)
            return;

        _active = active;
        _renderer.sharedMaterial = active ? _activeMaterial : _inactiveMaterial;
    }

    private void OnDisable()
    {
        _active = false;
        if (_renderer != null)
            _renderer.sharedMaterial = _inactiveMaterial;
    }
}
