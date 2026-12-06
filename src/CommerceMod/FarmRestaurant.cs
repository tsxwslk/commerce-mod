using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class FarmRestaurant
{
    internal const string BuildingId = "tsxwslk.CommerceMod_Restaurant";
    internal const string LargeBuildingId = "tsxwslk.CommerceMod_LargeRestaurant";
    internal const string DeluxeBuildingId = "tsxwslk.CommerceMod_DeluxeRestaurant";
    private const string OpenKey = "tsxwslk.CommerceMod/RestaurantOpen";
    private const string FurnishedKey = "tsxwslk.CommerceMod/RestaurantFurnished";
    private const string PrepKey = "tsxwslk.CommerceMod/RestaurantPrep";
    private const string MenuKey = "tsxwslk.CommerceMod/RestaurantMenu/";
    private const string CookingRecipesAsset = "Data/CookingRecipes";
    private static IGameContentHelper gameContent = null!;
    private static HashSet<string>? recipeDishes;

    internal static void Register(IModHelper helper)
    {
        gameContent = helper.GameContent;
        helper.Events.Content.AssetsInvalidated += (_, e) =>
        {
            if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo(CookingRecipesAsset) || name.IsEquivalentTo("Data/Objects")))
                recipeDishes = null;
        };
        GameStateQuery.Register("tsxwslk.CommerceMod_RestaurantUnlocked", (_, _) =>
            MarketStock.IsCommerceFarmHost() && CommerceBoard.HasCompletedTasting(Game1.getFarm()));
        GameStateQuery.Register("tsxwslk.CommerceMod_RestaurantCanUpgrade", (query, _) =>
            query.Length == 2 && MarketStock.IsCommerceFarmHost() && GetBuildings(Game1.getFarm())
                .Any(building => building.buildingType.Value == query[1] && GetRoom(building) is not null));
        RestaurantInterior.Register(helper);

        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (!MarketStock.IsCommerceFarmHost())
                return;
            foreach (Building building in GetBuildings(Game1.getFarm()))
                Prepare(building);
        };
        helper.Events.World.BuildingListChanged += (_, e) =>
        {
            if (!MarketStock.IsCommerceFarmHost() || e.Location != Game1.getFarm())
                return;
            foreach (Building building in e.Added.Where(IsRestaurant))
                Prepare(building);
        };
    }

    internal static void Prepare(Building building)
    {
        building.updateInteriorWarps();
        if (building.modData.ContainsKey(FurnishedKey) || building.GetIndoors() is not GameLocation room)
            return;

        var tile = new Vector2(10, 4);
        if (room.objects.ContainsKey(tile))
            return;
        var chest = new Chest(playerChest: true, tile, "BigChest");
        chest.resetLidFrame();
        chest.modData[PrepKey] = "1";
        room.objects.Add(tile, chest);

        Furniture table = ItemRegistry.Create<Furniture>("(F)1216").SetPlacement(5, 5);
        room.furniture.Add(table);
        int bottom = 5 + table.getTilesHigh();
        room.furniture.Add(ItemRegistry.Create<Furniture>("(F)0").SetPlacement(5, 4));
        room.furniture.Add(ItemRegistry.Create<Furniture>("(F)0").SetPlacement(6, 4));
        room.furniture.Add(ItemRegistry.Create<Furniture>("(F)0").SetPlacement(5, bottom, 2));
        room.furniture.Add(ItemRegistry.Create<Furniture>("(F)0").SetPlacement(6, bottom, 2));
        building.modData[FurnishedKey] = "1";
    }

    internal static bool IsRestaurant(Building building) => building.buildingType.Value == BuildingId
        || IsUpgrade(building.buildingType.Value);

    internal static bool IsUpgrade(string id) => id is LargeBuildingId or DeluxeBuildingId;
    internal static IEnumerable<Building> GetBuildings(Farm farm) => farm.buildings.Where(IsRestaurant);
    internal static GameLocation? GetRoom(Building building) =>
        !building.isMoving && !building.isUnderConstruction(ignoreUpgrades: false) ? building.GetIndoors() : null;

    internal static GameLocation? CurrentRoom() => MarketStock.IsCommerceFarmHost()
        && Game1.currentLocation?.ParentBuilding is Building building && IsRestaurant(building)
        && GetRoom(building) == Game1.currentLocation ? Game1.currentLocation : null;

    internal static bool IsOpen(GameLocation room) => room.modData.GetValueOrDefault(OpenKey) == "1";
    internal static void ToggleOpen(GameLocation room) => room.modData[OpenKey] = IsOpen(room) ? "0" : "1";

    internal static IReadOnlySet<string> RecipeDishes() => recipeDishes ??= ReadRecipeDishes();

    private static HashSet<string> ReadRecipeDishes()
    {
        var dishes = new HashSet<string>(StringComparer.Ordinal);
        foreach (string recipe in gameContent.Load<Dictionary<string, string>>(CookingRecipesAsset).Values)
        {
            string[] fields = recipe.Split('/');
            if (fields.Length < 3)
                continue;

            // The output field is a list of item ID and quantity pairs, including recipes with multiple possible outputs.
            string[] outputs = ArgUtility.SplitBySpace(fields[2]);
            for (int i = 0; i < outputs.Length; i += 2)
            {
                if (ItemRegistry.GetData(outputs[i]) is { } item && item.GetItemTypeId() == "(O)")
                    dishes.Add(item.QualifiedItemId);
            }
        }
        return dishes;
    }

    internal static IEnumerable<string> MenuDishes(GameLocation room) =>
        RecipeDishes().Where(id => IsListed(room, id));

    internal static bool IsListed(GameLocation room, string itemId) => room.modData.ContainsKey(MenuKey + itemId);
    internal static void ToggleDish(GameLocation room, string itemId)
    {
        if (!room.modData.Remove(MenuKey + itemId) && RecipeDishes().Contains(itemId))
            room.modData[MenuKey + itemId] = "1";
    }

    internal static IEnumerable<Chest> Chests(GameLocation room) => room.objects.Pairs
        .OrderBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X).Select(pair => pair.Value).OfType<Chest>()
        .Where(chest => chest is { SpecialChestType: Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest }
            && chest.playerChest.Value && !chest.giftbox.Value && !chest.fridge.Value && chest.GlobalInventoryId is null);

    internal static bool IsPrepChest(Chest chest) => chest.modData.ContainsKey(PrepKey);
    internal static void TogglePrepChest(Chest chest)
    {
        if (!chest.modData.Remove(PrepKey))
            chest.modData[PrepKey] = "1";
    }

    internal static Dictionary<string, int> CountServings(GameLocation room) => PrepStock(room)
        .GroupBy(item => item.QualifiedItemId)
        .ToDictionary(group => group.Key, group => group.Sum(item => item.Stack));

    private static IEnumerable<Object> PrepStock(GameLocation room) => Chests(room).Where(IsPrepChest)
        .SelectMany(chest => chest.GetItemsForPlayer(Game1.MasterPlayer.UniqueMultiplayerID).OfType<Object>());

    internal static bool HasFood(GameLocation room) => PrepStock(room).Any(item => item.Stack > 0
        && IsListed(room, item.QualifiedItemId) && RecipeDishes().Contains(item.QualifiedItemId));

    internal static Object? TakeServing(GameLocation room, string itemId)
    {
        foreach (Chest chest in Chests(room).Where(chest => IsPrepChest(chest) && !chest.GetMutex().IsLocked()))
        {
            var items = chest.GetItemsForPlayer(Game1.MasterPlayer.UniqueMultiplayerID);
            if (items.OfType<Object>().FirstOrDefault(item => item.QualifiedItemId == itemId && item.Stack > 0) is not Object food)
                continue;
            Object serving = (Object)food.getOne();
            items.Reduce(food, 1);
            return serving;
        }
        return null;
    }
}
