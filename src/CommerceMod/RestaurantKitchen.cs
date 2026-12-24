using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Inventories;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class RestaurantKitchen
{
    internal const string Stove = "(BC)tsxwslk.CommerceMod_CommercialStove";
    internal const string Fridge = "(BC)tsxwslk.CommerceMod_CommercialFridge";
    internal static ITranslationHelper Text { get; private set; } = null!;

    internal static void Register(string modId, ITranslationHelper translation)
    {
        Text = translation;
        var harmony = new Harmony(modId);
        StoveRange.Register(harmony);
        void Hook(string method, string prefix) => harmony.Patch(AccessTools.Method(typeof(Object), method),
            prefix: new HarmonyMethod(typeof(RestaurantKitchen), prefix));
        Hook(nameof(Object.placementAction), nameof(Place));
        Hook(nameof(Object.checkForAction), nameof(Open));
        Hook(nameof(Object.minutesElapsed), nameof(Tick));
        Hook(nameof(Object.performToolAction), nameof(Protect));
        Hook(nameof(Object.onExplosion), nameof(Protect));
        harmony.Patch(AccessTools.Method(typeof(Object), nameof(Object.ShouldWobble)),
            postfix: new HarmonyMethod(typeof(RestaurantKitchen), nameof(WobbleWhileCooking)));
    }

    // Legacy compact stoves still use the original animation. The range draws its own frames.
    private static void WobbleWhileCooking(Object __instance, ref bool __result)
    {
        if (__instance.showNextIndex.Value && __instance.QualifiedItemId == Stove)
            __result = true;
    }

    internal static bool IsRestaurant(GameLocation room) => FarmRestaurant.IsDiningBuilding(room.ParentBuilding)
        && !FarmRestaurant.IsBar(room.ParentBuilding);

    private static bool Place(Object __instance, GameLocation location, int x, int y, ref bool __result)
    {
        if (__instance.QualifiedItemId is not (Stove or Fridge))
            return true;
        __result = false;
        if (!IsRestaurant(location))
        {
            Game1.showRedMessage(Text.Get("kitchen.location"));
            return false;
        }
        var tile = new Vector2(x / Game1.tileSize, y / Game1.tileSize);
        if (location.objects.ContainsKey(tile))
            return false;
        if (__instance.QualifiedItemId == Stove)
        {
            __result = StoveRange.Place(location, tile);
            return false;
        }

        // A vanilla, serializable 70-slot chest. The fridge flag excludes it from prep selection.
        var fridge = new Chest(true, tile, __instance.ItemId) { SpecialChestType = Chest.SpecialChestTypes.BigChest };
        fridge.fridge.Value = true;
        fridge.lidFrameCount.Value = 2;
        fridge.resetLidFrame();
        location.objects.Add(tile, fridge);
        location.playSound("hammer");
        __result = true;
        return false;
    }

    private static bool Open(Object __instance, Farmer who, bool justCheckingForActivity, ref bool __result)
    {
        if (__instance.QualifiedItemId != Stove)
            return true;
        __result = true;
        if (!justCheckingForActivity && who.IsLocalPlayer)
        {
            if (FarmRestaurant.CurrentRoom() is { } room && room == __instance.Location && IsRestaurant(room)
                && StoveRange.Center(__instance) is { } stove)
                Game1.activeClickableMenu = new KitchenMenu(stove, Text);
            else
                Game1.showRedMessage(Text.Get("kitchen.host"));
        }
        return false;
    }

    private static bool Protect(Object __instance)
    {
        if (__instance.QualifiedItemId != Stove || StoveRange.Center(__instance)?.modData.ContainsKey(KitchenQueue.Key) != true)
            return true;
        if (__instance.Location == Game1.currentLocation)
            Game1.showRedMessage(Text.Get("kitchen.occupied"));
        return false;
    }

    // The game calls this both off-screen and with a single long interval overnight.
    private static void Tick(Object __instance, int minutes)
    {
        if (minutes > 0 && __instance.QualifiedItemId == Stove && Game1.IsMasterGame
            && __instance.modData.ContainsKey(KitchenQueue.Key) && __instance.Location is { } room && IsRestaurant(room))
            KitchenQueue.Read(__instance).Advance(__instance, minutes);
    }

    internal static IEnumerable<Chest> Fridges(GameLocation room) => room.objects.Pairs
        .Where(p => p.Value.QualifiedItemId == Fridge).OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X)
        .Select(p => p.Value).OfType<Chest>().Where(c => !c.GetMutex().IsLocked());

    internal sealed record Dish(CraftingRecipe Recipe, Object Food);

    internal static IEnumerable<Dish> Learned(Farmer player)
    {
        foreach (string name in player.cookingRecipes.Keys.Where(CraftingRecipe.cookingRecipes.ContainsKey))
        {
            var recipe = new CraftingRecipe(name, true);
            // Only fixed outputs can be safely reconstructed from a prepaid batch after a save.
            if (recipe.itemToProduce.Count != 1 || recipe.numberProducedPerCraft is < 1 or > KitchenQueue.Capacity
                || recipe.recipeList.Count == 0 || recipe.recipeList.Values.Any(n => n <= 0 || n > int.MaxValue / KitchenQueue.Capacity)
                || ItemRegistry.GetData(recipe.itemToProduce[0]) is not { } data || data.GetItemTypeId() != "(O)")
                continue;
            yield return new Dish(recipe, ItemRegistry.Create<Object>(data.QualifiedItemId));
        }
    }

    // Build a snapshot once per refresh. Plan specific ingredients before categories (e.g. a
    // particular fish plus any fish), reserving each unit at most once even across inventories.
    internal sealed class Stock
    {
        private readonly (IInventory Source, Item Item)[] stacks;
        private readonly Dictionary<string, int[]> matches = new();

        internal Stock(Farmer player, IEnumerable<Chest> fridges)
        {
            stacks = BouquetWorkbench.Sources(player, fridges)
                .SelectMany(source => source.OfType<Object>().Where(i => !i.bigCraftable.Value && i.Stack > 0)
                    .Select(i => (Source: source, Item: (Item)i))).OrderBy(s => s.Item.Quality).ToArray();
        }

        private int[] Matches(string id)
        {
            if (!matches.TryGetValue(id, out int[]? indices))
                matches[id] = indices = Enumerable.Range(0, stacks.Length)
                    .Where(i => CraftingRecipe.ItemMatchesForCrafting(stacks[i].Item, id)).ToArray();
            return indices;
        }

        internal int Count(string id) => Matches(id).Sum(i => stacks[i].Item.Stack);

        private Dictionary<int, int>? Plan(CraftingRecipe recipe, int times)
        {
            var used = new Dictionary<int, int>();
            foreach (var (id, count) in recipe.recipeList.OrderBy(pair => pair.Key.StartsWith('-')))
            {
                int need = count * times;
                foreach (int i in Matches(id))
                {
                    int taken = used.GetValueOrDefault(i);
                    int amount = Math.Min(need, stacks[i].Item.Stack - taken);
                    used[i] = taken + amount;
                    need -= amount;
                    if (need == 0)
                        break;
                }
                if (need > 0)
                    return null;
            }
            return used;
        }

        internal int Available(CraftingRecipe recipe)
        {
            int high = Math.Min(KitchenQueue.Capacity / recipe.numberProducedPerCraft,
                recipe.recipeList.Min(pair => Count(pair.Key) / pair.Value));
            if (high == 0 || Plan(recipe, high) != null)
                return high;
            int low = 0;
            while (low + 1 < high)
            {
                int middle = (low + high) / 2;
                if (Plan(recipe, middle) == null) high = middle;
                else low = middle;
            }
            return low;
        }

        internal bool Consume(Farmer player, CraftingRecipe recipe, int times)
        {
            if (Plan(recipe, times) is not { } plan)
                return false;
            foreach (var (index, amount) in plan)
            {
                var (source, item) = stacks[index];
                source.Reduce(item, amount, false);
            }
            foreach (var source in plan.Keys.Select(i => stacks[i].Source).Distinct())
                if (!ReferenceEquals(source, player.Items))
                    source.RemoveEmptySlots();
            return true;
        }
    }

    internal static bool Start(Object stove, Farmer player, Dish dish, int times, IEnumerable<Chest> fridges)
    {
        var queue = KitchenQueue.Read(stove);
        var recipe = dish.Recipe;
        if (times < 1 || times > queue.Space / recipe.numberProducedPerCraft || !player.cookingRecipes.ContainsKey(recipe.name)
            || !CraftingRecipe.cookingRecipes.ContainsKey(recipe.name) || !new Stock(player, fridges).Consume(player, recipe, times))
            return false;
        queue.Append(stove, dish.Food.QualifiedItemId, recipe.numberProducedPerCraft, times);
        return true;
    }
}
