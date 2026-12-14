using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

// The active bouquet uses the game's held item and timer. Only prepaid waiting jobs
// and uncollected output need extra save data, scoped to this particular workbench.
internal sealed class BouquetQueue
{
    private const string Key = "tsxwslk.CommerceMod/BouquetQueue";
    internal const int Capacity = 99;
    internal sealed record Batch(string Output, int Count, int Minutes);
    public List<Batch> Waiting { get; init; } = new();
    public Dictionary<string, int> Finished { get; init; } = new();

    internal static BouquetQueue Read(Object bench) => bench.modData.TryGetValue(Key, out string data)
        ? JsonSerializer.Deserialize<BouquetQueue>(data)! : new();

    internal int Space(Object bench) => Capacity - Waiting.Sum(job => job.Count) - Finished.Values.Sum()
        - (bench.heldObject.Value is null ? 0 : 1);

    internal int Ready(Object bench) => Finished.Values.Sum() + (bench.readyForHarvest.Value ? 1 : 0);

    private void Save(Object bench)
    {
        if (Waiting.Count == 0 && Finished.Count == 0)
            bench.modData.Remove(Key);
        else
            bench.modData[Key] = JsonSerializer.Serialize(this);
    }

    internal void Append(Object bench, BouquetWorkbench.Recipe recipe, int quantity)
    {
        if (quantity == 0)
            return;
        if (Waiting.LastOrDefault() is Batch last && last.Output == recipe.OutputId)
            Waiting[^1] = last with { Count = last.Count + quantity };
        else
            Waiting.Add(new Batch(recipe.OutputId, quantity, recipe.Rule.MinutesUntilReady));
        Save(bench);
    }

    internal static void Register(Harmony harmony, ITranslationHelper translation)
    {
        messages = translation;
        harmony.Patch(AccessTools.Method(typeof(Object), nameof(Object.minutesElapsed)),
            prefix: new HarmonyMethod(typeof(BouquetQueue), nameof(Advance)));
        foreach (string method in new[] { nameof(Object.performToolAction), nameof(Object.onExplosion) })
            harmony.Patch(AccessTools.Method(typeof(Object), method),
                prefix: new HarmonyMethod(typeof(BouquetQueue), nameof(ProtectBench)));
    }

    private static ITranslationHelper messages = null!;

    private static bool ProtectBench(Object __instance)
    {
        if (__instance.QualifiedItemId != BouquetWorkbench.Id || (__instance.heldObject.Value is null && !__instance.modData.ContainsKey(Key)))
            return true;
        if (__instance.Location == Game1.currentLocation)
            Game1.showRedMessage(messages.Get("bouquet.occupied"));
        return false;
    }

    // A single overnight tick can finish several bouquets. Leave the last partial
    // tick (or the last completed bouquet) to the normal machine logic.
    private static void Advance(Object __instance, ref int minutes)
    {
        Object bench = __instance;
        if (minutes <= 0 || bench.QualifiedItemId != BouquetWorkbench.Id || !Game1.IsMasterGame
            || !bench.modData.ContainsKey(Key) || bench.heldObject.Value is null || bench.readyForHarvest.Value
            || bench.MinutesUntilReady > minutes || !bench.ShouldTimePassForMachine())
            return;
        var queue = Read(bench);
        if (queue.Waiting.Count == 0)
            return;
        while (queue.Waiting.Count > 0 && minutes >= bench.MinutesUntilReady)
        {
            Batch next = queue.Waiting[0];
            string done = bench.heldObject.Value.QualifiedItemId;
            queue.Finished[done] = queue.Finished.GetValueOrDefault(done) + 1;
            minutes -= Math.Max(0, bench.MinutesUntilReady);
            // Workbench recipes always yield one fixed, ordinary-quality item.
            bench.heldObject.Value = ItemRegistry.Create<Object>(next.Output);
            bench.MinutesUntilReady = next.Minutes;
            bench.lastInputItem.Value = null;
            bench.lastOutputRuleId.Value = null;
            if (next.Count == 1)
                queue.Waiting.RemoveAt(0);
            else
                queue.Waiting[0] = next with { Count = next.Count - 1 };
        }
        queue.Save(bench);
    }

    internal static void Collect(Object bench, Farmer player)
    {
        var queue = Read(bench);
        int collected = 0;
        foreach (string id in queue.Finished.Keys.ToArray())
        {
            while (queue.Finished[id] > 0)
            {
                var item = ItemRegistry.Create<Object>(id);
                if (!player.couldInventoryAcceptThisItem(item) || !player.addItemToInventoryBool(item))
                    break;
                queue.Finished[id]--;
                collected++;
            }
            if (queue.Finished[id] == 0)
                queue.Finished.Remove(id);
        }
        queue.Save(bench);
        if (bench.readyForHarvest.Value)
            bench.checkForAction(player);
        else if (collected > 0)
            Game1.playSound("coin");
        if (queue.Finished.Count > 0)
            Game1.showRedMessage(messages.Get("bouquet.full"));
    }
}
