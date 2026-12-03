using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace CommerceMod;

internal static class TreeDrawPatch
{
    private const float VanillaDivisor = 1_000_000f;

    internal static void Apply(string modId, IMonitor monitor)
    {
        try
        {
            new Harmony(modId).Patch(
                AccessTools.Method(typeof(Tree), nameof(Tree.draw), new[] { typeof(SpriteBatch) }),
                transpiler: new HarmonyMethod(typeof(TreeDrawPatch), nameof(Transpile)));
        }
        catch (Exception ex)
        {
            monitor.Log($"Couldn't adjust tree draw order for the Commerce Farm. {ex}", LogLevel.Warn);
        }
    }

    private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        var matcher = new CodeMatcher(instructions).MatchStartForward(
            new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(Vector2), nameof(Vector2.X))),
            new CodeMatch(OpCodes.Ldc_R4, VanillaDivisor),
            new CodeMatch(OpCodes.Div),
            new CodeMatch(OpCodes.Sub));

        if (!matcher.IsValid)
            throw new InvalidOperationException("The game's tree draw order calculation was not found.");

        matcher.Advance(1).Set(OpCodes.Ldarg_0, null).Advance(1).Insert(
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(TreeDrawPatch), nameof(GetHorizontalDepthDivisor))));
        return matcher.InstructionEnumeration();
    }

    private static float GetHorizontalDepthDivisor(Tree tree)
    {
        if (tree.Location is not Farm farm || Game1.GetFarmTypeID() != ModEntry.CommerceFarmId)
            return VanillaDivisor;

        // Keep the left-to-right ordering while using at most half the depth gap above the stump.
        return Math.Max(VanillaDivisor, farm.Map.Layers[0].LayerWidth * 10_000f);
    }
}
