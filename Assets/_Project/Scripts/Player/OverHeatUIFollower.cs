using System;
using UnityEngine;

public class OverHeatUIFollower : MonoBehaviour
{
    [Tooltip("銃口側のUI用Transform")]
    [SerializeField]
    private Transform _muzzle;

    private WeaponAnchorRegistry.WeaponAnchorId _muzzleId = WeaponAnchorRegistry
        .WeaponAnchorId
        .MuzzleStop;

    [Tooltip("引き金側のUI用Transform")]
    [SerializeField]
    private Transform _trigger;

    private WeaponAnchorRegistry.WeaponAnchorId _triggerId = WeaponAnchorRegistry
        .WeaponAnchorId
        .OverHeatIndicator;

    void OnEnable()
    {
        if (_muzzle == null || _trigger == null)
            return;
        WeaponAnchorRegistry.Register(_muzzleId, _muzzle);
        WeaponAnchorRegistry.Register(_triggerId, _trigger);
    }

    void OnDisable()
    {
        WeaponAnchorRegistry.Unregister(_muzzleId);
        WeaponAnchorRegistry.Unregister(_triggerId);
    }
}
