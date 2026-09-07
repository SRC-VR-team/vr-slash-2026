using System.Collections.Generic;
using UnityEngine;

public static class WeaponAnchorRegistry
{
    public enum WeaponAnchorId
    {
        OverHeatIndicator,

        MuzzleStop,
    }

    public static readonly Dictionary<WeaponAnchorId, Pose> AnchorDict =
        new Dictionary<WeaponAnchorId, Pose>();

    public static void Register(WeaponAnchorId id, Pose pose)
    {
        AnchorDict[id] = pose;
    }

    public static void Unregister(WeaponAnchorId id)
    {
        AnchorDict.Remove(id);
    }

    public static void TryGet(WeaponAnchorId id, out Pose pose)
    {
        AnchorDict.TryGetValue(id, out pose);
    }
}
