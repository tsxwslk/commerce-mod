using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Machines;
using StardewValley.Inventories;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class BouquetWorkbench
{
    internal const string Id = "(BC)" + CommerceBoard.WorkbenchId;
    internal static readonly string[] Seasons = { "SpringBouquet", "SummerBouquet", "FallBouquet", "WinterBouquet" };
    internal sealed record Material(string Id, int Count);
    internal sealed record Recipe(string Season, MachineOutputRule Rule, string OutputId, Material[] Materials)
    {
        internal bool IsSpecial => Rule.Id != Season;
        internal bool UsesFlower(string? id) => Rule.Triggers.Any(trigger => trigger.RequiredItemId == id);
    }

    internal static void Register(string modId, IModHelper helper)
    {
        helper.Events.Input.ButtonPressed += (_, e) => OnAction(e, helper);
        var harmony = new Harmony(modId);
        BouquetQueue.Register(harmony, helper.Translation);
        harmony.Patch(AccessTools.Method(typeof(Object), nameof(Object.PlaceInMachine)),
            prefix: new HarmonyMethod(typeof(BouquetWorkbench), nameof(LoadMachine)));
    }

    private static void OnAction(ButtonPressedEventArgs e, IModHelper helper)
    {
        if (!e.Button.IsActionButton() || !Context.IsPlayerFree || helper.Input.IsSuppressed(e.Button))
            return;
        Vector2 tile = e.Cursor.GrabTile;
        if (!Utility.tileWithinRadiusOfPlayer((int)tile.X, (int)tile.Y, 1, Game1.player)
            || !Game1.currentLocation.objects.TryGetValue(tile, out Object bench) || bench.QualifiedItemId != Id
            || (bench.readyForHarvest.Value && BouquetQueue.Read(bench).Finished.Count == 0))
            return;

        if (bench.MinutesUntilReady > 0 && Game1.player.ActiveObject?.QualifiedItemId == "(O)872") // Fairy Dust
            return;

        Recipe[] recipes = Recipes(bench.GetMachineData());
        if (recipes.Length == 0)
            return;
        helper.Input.Suppress(e.Button);
        Game1.activeClickableMenu = new BouquetMenu(bench, recipes, helper.Translation);
    }

    // Each flower is a valid input trigger, but a bouquet needs the full set exactly once.
    internal static Recipe[] Recipes(MachineData data)
    {
        var recipes = new List<Recipe>();
        bool gardenUnlocked = CommerceBoard.GardenUnlocked();
        var extras = data.AdditionalConsumedItems.Select(extra => new Material(extra.ItemId, extra.RequiredCount));
        foreach (string season in Seasons)
        {
            // Specialty rule IDs extend their basic season's ID, e.g. SpringBouquet_FirstMeeting.
            string prefix = season + "_";
            foreach (var rule in data.OutputRules.Where(rule => rule.Id == season
                || (gardenUnlocked && rule.Id.StartsWith(prefix, StringComparison.Ordinal))))
            {
                var flowers = rule.Triggers.Select(t => new Material(t.RequiredItemId, t.RequiredCount));
                recipes.Add(new Recipe(season, rule, rule.OutputItem[0].ItemId, flowers.Concat(extras).ToArray()));
            }
        }
        return recipes.ToArray();
    }

    internal static IEnumerable<Chest> Nearby(Object bench)
    {
        var bounds = new Rectangle(bench.TileLocation.ToPoint(), new Point(1, 1));
        foreach (Chest chest in MarketStock.AdjacentChests(bench.Location, bounds))
            yield return chest;
        if (bench.Location.objects.TryGetValue(bench.TileLocation - Vector2.UnitY, out Object above)
            && above is Chest { SpecialChestType: Chest.SpecialChestTypes.AutoLoader } hopper)
            yield return hopper;
    }

    internal static IInventory[] Sources(Farmer player, IEnumerable<Chest> chests) => chests
        .Select(chest => chest.GetItemsForPlayer(player.UniqueMultiplayerID)).Prepend<IInventory>(player.Items).ToArray();

    internal static int Count(IEnumerable<IInventory> sources, Material material) =>
        sources.Sum(items => items.CountId(material.Id));

    internal static bool CanMake(IInventory[] sources, Recipe recipe) =>
        recipe.Materials.All(material => Count(sources, material) >= material.Count);

    // Hoppers supply their own inventory. Never take a second ingredient from the farmer in this path.
    private static bool LoadMachine(Object __instance, MachineData machineData, Item? inputItem, bool probe, Farmer who,
        ref bool __result)
    {
        if (__instance.QualifiedItemId != Id)
            return true;
        __result = false;
        if (Object.autoLoadFrom is not { } hopper || inputItem is null || __instance.heldObject.Value is not null)
            return false;

        IInventory[] sources = { hopper };
        Recipe[] matches = Recipes(machineData).Where(r => CanMake(sources, r)).Take(2).ToArray();
        if (matches.Length == 1 && matches[0].UsesFlower(inputItem.QualifiedItemId))
            __result = probe || Start(__instance, who, matches[0], sources, 1);
        return false;
    }

    internal static bool Start(Object bench, Farmer player, Recipe recipe, IInventory[] sources, int quantity)
    {
        var queue = BouquetQueue.Read(bench);
        bool idle = bench.heldObject.Value is null;
        if (quantity < 1 || quantity > queue.Space(bench) || bench.readyForHarvest.Value
            || idle != (bench.MinutesUntilReady <= 0)
            || (recipe.IsSpecial && !CommerceBoard.GardenUnlocked()))
            return false;

        var deductions = new List<(IInventory Items, Item Item, int Amount)>();
        foreach (Material material in recipe.Materials)
        {
            int remaining = material.Count * quantity;
            // Stable sorting keeps backpack slots ahead of chest slots for equal quality.
            var stacks = sources.SelectMany(items => items.Where(item => item?.QualifiedItemId == material.Id)
                .Select(item => (Items: items, Item: item))).OrderBy(stack => stack.Item.Quality);
            foreach (var stack in stacks)
            {
                int amount = Math.Min(remaining, stack.Item.Stack);
                deductions.Add((stack.Items, stack.Item, amount));
                remaining -= amount;
                if (remaining == 0)
                    break;
            }
            if (remaining > 0)
                return false;
        }

        // OutputMachine sets the normal timer, output rule and held item without consuming the trigger again.
        if (idle && !bench.OutputMachine(bench.GetMachineData(), recipe.Rule, deductions[0].Item, player, bench.Location, false, false))
            return false;
        foreach (var take in deductions)
            take.Items.Reduce(take.Item, take.Amount, false);
        foreach (IInventory source in deductions.Select(take => take.Items).Distinct())
        {
            if (!ReferenceEquals(source, player.Items))
                source.RemoveEmptySlots();
        }
        queue.Append(bench, recipe, idle ? quantity - 1 : quantity);
        return true;
    }
}
