using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;

namespace CommerceMod;

internal static class CrownDaisyDrawPatch
{
    internal static void Apply(string modId)
    {
        new Harmony(modId).Patch(AccessTools.Method(typeof(Crop), "getSourceRect"),
            postfix: new HarmonyMethod(typeof(CrownDaisyDrawPatch), nameof(ShowRegrowth)));
    }

    private static void ShowRegrowth(Crop __instance, ref Rectangle __result)
    {
        if (!__instance.fullyGrown.Value || __instance.dead.Value
            || __instance.netSeedIndex.Value != "tsxwslk.CommerceMod_CrownDaisySeeds")
            return;

        // After harvest the game counts down to zero. Reuse the first growth cycle's leaf and mature sprites.
        int frame = __instance.dayOfCurrentPhase.Value switch
        {
            >= 3 => 7,
            2 => 3,
            1 => 4,
            _ => 5
        };
        __result.X = frame * __result.Width;
    }
}
