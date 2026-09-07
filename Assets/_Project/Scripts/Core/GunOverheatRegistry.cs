using UnityEngine;

public static class GunOverheatRegistry
{
    public static float OverheatPercentage = 0;

    public static bool IsOverHeat = false;

    public static void Register(float percentage, bool isOverHeat)
    {
        OverheatPercentage = percentage;
        IsOverHeat = isOverHeat;
    }

    public static void Unregister()
    {
        OverheatPercentage = 0;
        IsOverHeat = false;
    }
}
