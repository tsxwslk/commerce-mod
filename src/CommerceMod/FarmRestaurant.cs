using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Extensions;
using StardewValley.GameData.Objects;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class FarmRestaurant
{
    internal const string BuildingId = "tsxwslk.CommerceMod_Restaurant";
    internal const string LargeBuildingId = "tsxwslk.CommerceMod_LargeRestaurant";
    internal const string DeluxeBuildingId = "tsxwslk.CommerceMod_DeluxeRestaurant";
    private const string BarBuildingId = "tsxwslk.CommerceMod_Bar";
    private const string LargeBarBuildingId = "tsxwslk.CommerceMod_LargeBar";
    private const string DeluxeBarBuildingId = "tsxwslk.CommerceMod_DeluxeBar";
    private const string OpenKey = "tsxwslk.CommerceMod/RestaurantOpen";
    private const string FurnishedKey = "tsxwslk.CommerceMod/RestaurantFurnished";
    private const string DiningTableId = "(F)807";
    internal const string TeaTableId = "(F)1216";
    private const string OakChairId = "(F)0";
    private const string PrepKey = "tsxwslk.CommerceMod/RestaurantPrep";
    private const string MenuKey = "tsxwslk.CommerceMod/RestaurantMenu/";
    private const string DrinkShopNameKey = "tsxwslk.CommerceMod/DrinkShopName";
    internal const int DrinkShopNameLimit = 12;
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
            MarketStock.IsCommerceFarmHost() && CommerceBoard.HasCompletedSeasonalTasting(Game1.getFarm()));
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
            foreach (Building building in e.Added.Where(IsDiningBuilding))
                Prepare(building);
        };
    }

    internal static void Prepare(Building building)
    {
        building.updateInteriorWarps();
        if (building.GetIndoors() is not GameLocation room)
            return;

        // Version 2 already used a long table in restaurants, but still a tea table in bars.
        string layoutVersion = IsBar(building) ? "3" : "2";
        if (building.modData.TryGetValue(FurnishedKey, out string? version))
        {
            if (version == "1" || (version == "2" && IsBar(building)))
            {
                UpgradeStarterTable(room);
                // Only inspect legacy layouts once; later edits belong to the player.
                building.modData[FurnishedKey] = layoutVersion;
            }
            return;
        }

        var tile = new Vector2(10, 4);
        if (room.objects.ContainsKey(tile))
            return;
        var chest = new Chest(playerChest: true, tile, "BigChest");
        chest.resetLidFrame();
        chest.modData[PrepKey] = "1";
        room.objects.Add(tile, chest);

        Furniture table = ItemRegistry.Create<Furniture>(DiningTableId).SetPlacement(4, 5);
        room.furniture.Add(table);
        foreach (var (position, rotation) in ChairLayout(table))
            room.furniture.Add(ItemRegistry.Create<Furniture>(OakChairId).SetPlacement(position, rotation));
        building.modData[FurnishedKey] = layoutVersion;
    }

    private static IEnumerable<(Point Position, int Rotation)> ChairLayout(Furniture table)
    {
        Point origin = table.TileLocation.ToPoint();
        int inset = table.QualifiedItemId == DiningTableId ? 1 : 0;
        foreach (int column in new[] { inset, table.getTilesWide() - 1 - inset })
        {
            yield return (origin + new Point(column, -1), 0);
            yield return (origin + new Point(column, table.getTilesHigh()), 2);
        }
    }

    private static void UpgradeStarterTable(GameLocation room)
    {
        // Upgrading the building can shift all five pieces, so match the set, not absolute coordinates.
        var candidates = room.furniture.Where(f => f.QualifiedItemId == TeaTableId).ToArray();
        if (candidates.Length != 1 || candidates[0].heldObject.Value is not null || candidates[0].modData.Any())
            return;
        Furniture old = candidates[0];
        var chairs = new List<Furniture>();
        foreach (var (position, rotation) in ChairLayout(old))
        {
            if (room.GetFurnitureAt(position.ToVector2()) is not Furniture chair || chair.QualifiedItemId != OakChairId
                || chair.currentRotation.Value != rotation || chair.HasSittingFarmers() || chair.modData.Any())
                return;
            chairs.Add(chair);
        }

        // Try both ways to expand the two-column set, without moving other furnishings or the door.
        foreach (int shift in new[] { 1, 2 })
        {
            var table = ItemRegistry.Create<Furniture>(DiningTableId).SetPlacement(old.TileLocation - Vector2.UnitX * shift);
            var layout = ChairLayout(table).ToArray();
            bool Free(Point tile) => room.isTileOnMap(tile) && FarmShop.GetInsideDoor(room) != tile
                && !room.IsTileBlockedBy(tile.ToVector2(), CollisionMask.All & ~CollisionMask.Furniture)
                && !room.furniture.Any(f => f != old && !chairs.Contains(f) && !f.isPassable()
                    && f.GetBoundingBox().Contains(tile.X * Game1.tileSize, tile.Y * Game1.tileSize));
            var footprint = new Rectangle((int)table.TileLocation.X, (int)table.TileLocation.Y, table.getTilesWide(), table.getTilesHigh());
            if (!layout.All(seat => Free(seat.Position)) || !footprint.GetPoints().All(Free))
                continue;

            room.furniture.Remove(old);
            room.furniture.Add(table);
            for (int i = 0; i < chairs.Count; i++)
                chairs[i].TileLocation = layout[i].Position.ToVector2();
            return;
        }
    }

    internal static bool IsDiningBuilding(Building? building) => building is not null && IsDiningBlueprint(building.buildingType.Value);

    internal static bool IsDiningBlueprint(string id) => id is BuildingId or BarBuildingId || IsUpgrade(id);

    internal static bool IsUpgrade(string id) => id is LargeBuildingId or DeluxeBuildingId or LargeBarBuildingId or DeluxeBarBuildingId;
    internal static bool IsBar(Building? building) =>
        building?.buildingType.Value is BarBuildingId or LargeBarBuildingId or DeluxeBarBuildingId;

    internal static string? DrinkShopName(Building building) => IsBar(building)
        ? building.modData.GetValueOrDefault(DrinkShopNameKey) : null;

    internal static void RenameDrinkShop(Building building, string name)
    {
        if (!IsBar(building))
            return;

        // SpriteText treats carets as line breaks. Blank restores the localized building label.
        name = new string(name.Where(c => !char.IsControl(c) && c != '^').Take(DrinkShopNameLimit).ToArray()).Trim();
        if (name.Length == 0)
            building.modData.Remove(DrinkShopNameKey);
        else
            building.modData[DrinkShopNameKey] = name;
    }

    internal static IEnumerable<Building> GetBuildings(Farm farm) => farm.buildings.Where(IsDiningBuilding);
    internal static GameLocation? GetRoom(Building building) =>
        !building.isMoving && !building.isUnderConstruction(ignoreUpgrades: false) ? building.GetIndoors() : null;

    internal static GameLocation? CurrentRoom() => MarketStock.IsCommerceFarmHost()
        && Game1.currentLocation?.ParentBuilding is Building building && IsDiningBuilding(building)
        && GetRoom(building) == Game1.currentLocation ? Game1.currentLocation : null;

    internal static bool IsOpen(GameLocation room) => BusinessHours.IsOpen(room, room.modData.GetValueOrDefault(OpenKey) == "1");
    internal static void ToggleOpen(GameLocation room) => room.modData[OpenKey] = room.modData.GetValueOrDefault(OpenKey) == "1" ? "0" : "1";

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

    internal static IEnumerable<string> MenuDishes(GameLocation room)
    {
        IEnumerable<string> menu = IsBar(room.ParentBuilding)
            ? PrepStock(room).Select(item => item.QualifiedItemId).Distinct().Where(IsBarDrink)
            : RecipeDishes();
        return menu.Where(id => IsListed(room, id));
    }

    internal static bool CanServe(GameLocation room, string itemId) => IsBar(room.ParentBuilding)
        ? IsBarDrink(itemId) : RecipeDishes().Contains(itemId);

    // Built-in drinks use matching coaster frames. Don't admit every IsDrink consumable (e.g. elixirs).
    internal static int DrinkFrame(string itemId) => itemId switch
    {
        "(O)348" => 0, // wine
        "(O)459" => 1, // mead
        "(O)346" => 2, // beer
        "(O)303" => 3, // pale ale
        "(O)395" => 4, // coffee
        "(O)253" => 5, // triple shot espresso
        "(O)614" => 6, // green tea
        "(O)350" => 7, // juice
        "(O)tsxwslk.CommerceMod_JNBayberryJuice" => 8,
        _ => -1
    };

    private static bool IsBarDrink(string itemId) => DrinkFrame(itemId) >= 0
        || (itemId.StartsWith("(O)Cornucopia_", StringComparison.Ordinal)
            && ItemRegistry.GetData(itemId)?.RawData is ObjectData { IsDrink: true, Edibility: > -300, Price: > 0 } drink
            && drink.ContextTags?.Contains("alcohol_item") == true);

    internal static bool IsListed(GameLocation room, string itemId) => room.modData.ContainsKey(MenuKey + itemId);
    internal static void ToggleDish(GameLocation room, string itemId)
    {
        if (!room.modData.Remove(MenuKey + itemId) && CanServe(room, itemId))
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

    internal static IEnumerable<Object> PrepStock(GameLocation room) => Chests(room).Where(IsPrepChest)
        .SelectMany(chest => chest.GetItemsForPlayer(Game1.MasterPlayer.UniqueMultiplayerID).OfType<Object>());

    internal static bool HasFood(GameLocation room) => PrepStock(room).Any(item => item.Stack > 0
        && IsListed(room, item.QualifiedItemId) && CanServe(room, item.QualifiedItemId));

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
