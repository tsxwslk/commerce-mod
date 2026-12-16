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
        bool jiangnan = seed?.StartsWith(Jiangnan.Prefix, StringComparison.Ordinal) == true;
        bool crownDaisy = seed == "tsxwslk.CommerceMod_CrownDaisySeeds";
        if (!garden && !jiangnan && !crownDaisy)
            return;

        int regrowDays = __instance.GetData()?.RegrowDays ?? -1;
        if (!crownDaisy && regrowDays <= 0)
            return;

        // Crop atlas frame selection depends on the remaining regrowth days.
        int daysLeft = __instance.dayOfCurrentPhase.Value;
        int frame;
        if (jiangnan)
        {
            // Frame 7 is freshly harvested; frames 4–5 show regrowth; frame 6 is ripe.
            frame = daysLeft switch
            {
                <= 0 => 6,
                _ when daysLeft >= regrowDays => 7,
                _ => 4 + Math.Min(1, (regrowDays - daysLeft) * 2 / regrowDays)
            };
        }
        else
        {
            frame = daysLeft switch
            {
                <= 0 => 5,
                1 when garden => 6,
                1 => 4,
                2 when garden && __instance.GetData()?.RegrowDays > 3 => 4,
                _ when daysLeft >= (__instance.GetData()?.RegrowDays ?? 3) => 7,
                _ => 3
            };
        }
        // Each texture row contains two eight-frame strips.
        int stripWidth = 8 * __result.Width;
        __result.X = __result.X / stripWidth * stripWidth + frame * __result.Width;
    }
}
