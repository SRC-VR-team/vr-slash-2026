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

    void OnDisable()
    {
        if (_muzzle == null || _trigger == null)
            return;
        WeaponAnchorRegistry.Unregister(_muzzleId);
        WeaponAnchorRegistry.Unregister(_triggerId);
    }

    // Update is called once per frame
    void Update()
    {
        if (_muzzle == null || _trigger == null)
            return;
        WeaponAnchorRegistry.Register(_muzzleId, new Pose(_muzzle.position, _muzzle.rotation));
        WeaponAnchorRegistry.Register(_triggerId, new Pose(_trigger.position, _trigger.rotation));
    }
}
