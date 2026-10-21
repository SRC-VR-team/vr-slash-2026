using System.Collections.Generic;
using UnityEngine;

public static class WeaponAnchorRegistry
{
    public enum WeaponAnchorId
    {
        OverHeatIndicator,

        MuzzleStop,
    }

    public static readonly Dictionary<WeaponAnchorId, Transform> AnchorDict =
        new Dictionary<WeaponAnchorId, Transform>();

    public static void Register(WeaponAnchorId id, Transform anchor)
    {
        AnchorDict[id] = anchor;
    }

    public static void Unregister(WeaponAnchorId id)
    {
        AnchorDict.Remove(id);
    }

    public static bool TryGet(WeaponAnchorId id, out Pose pose)
    {
        if (AnchorDict.TryGetValue(id, out Transform anchor) && anchor != null)
        {
            pose = new Pose(anchor.position, anchor.rotation);
            return true;
        }

        pose = default;
        return false;
    }
}
