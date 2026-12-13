using System;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;

namespace CommerceMod;

internal static class CropRegrowthPatch
{
    internal static void Apply(string modId)
    {
        new Harmony(modId).Patch(AccessTools.Method(typeof(Crop), "getSourceRect"),
            postfix: new HarmonyMethod(typeof(CropRegrowthPatch), nameof(ShowRegrowth)));
    }

    private static void ShowRegrowth(Crop __instance, ref Rectangle __result)
    {
        if (!__instance.fullyGrown.Value || __instance.dead.Value)
            return;

        string seed = __instance.netSeedIndex.Value;
        bool garden = seed?.StartsWith("tsxwslk.CommerceMod_Garden", StringComparison.Ordinal) == true;
        if (!garden && seed != "tsxwslk.CommerceMod_CrownDaisySeeds")
            return;

        // The last two frames are the partly open flowers and the freshly cut plant.
        int daysLeft = __instance.dayOfCurrentPhase.Value;
        int frame = daysLeft switch
        {
            <= 0 => 5,
            1 when garden => 6,
            1 => 4,
            2 when garden && __instance.GetData()?.RegrowDays > 3 => 4,
            _ when daysLeft >= (__instance.GetData()?.RegrowDays ?? 3) => 7,
            _ => 3
        };
        // Each texture row contains two eight-frame strips.
        int stripWidth = 8 * __result.Width;
        __result.X = __result.X / stripWidth * stripWidth + frame * __result.Width;
    }
}
