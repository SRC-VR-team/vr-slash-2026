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

    void OnEnable()
    {
        Application.onBeforeRender += SetPositionAndRotation;
    }

    void OnDisable()
    {
        Application.onBeforeRender -= SetPositionAndRotation;
    }

    void LateUpdate()
    {
        SetPositionAndRotation();
    }

    // OVRの描画直前の手姿勢更新後に、同じ姿勢でUIも配置する。
    [BeforeRenderOrder(100)]
    private void SetPositionAndRotation()
    {
        if (WeaponAnchorRegistry.TryGet(_circleId, out Pose circlePose))
            _circle.SetPositionAndRotation(circlePose.position, circlePose.rotation);

        if (WeaponAnchorRegistry.TryGet(_crossId, out Pose crossPose))
            _cross.SetPositionAndRotation(crossPose.position, crossPose.rotation);
    }
}
