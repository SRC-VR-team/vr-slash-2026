using System;
using UnityEngine;

public class OverHeatAnchor : MonoBehaviour
{
    [SerializeField]
    private Transform _circle;

    [SerializeField]
    private WeaponAnchorRegistry.WeaponAnchorId _circleId;

    [SerializeField]
    private Transform _cross;

    [SerializeField]
    private WeaponAnchorRegistry.WeaponAnchorId _crossId;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        SetPositionAndRotation();
    }

    // Update is called once per frame
    void Update()
    {
        SetPositionAndRotation();
    }

    private void SetPositionAndRotation()
    {
        WeaponAnchorRegistry.TryGet(_circleId, out Pose circlePose);
        _circle.SetPositionAndRotation(circlePose.position, circlePose.rotation);

        WeaponAnchorRegistry.TryGet(_crossId, out Pose crossPose);
        _cross.SetPositionAndRotation(crossPose.position, crossPose.rotation);
    }
}
