using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;

namespace CommerceMod;

internal static class ProduceShop
{
    private const string BuildingId = "tsxwslk.CommerceMod_ProduceShop";
    private const string OpenKey = "tsxwslk.CommerceMod/ProduceShopOpen";
    private const string FurnishedKey = "tsxwslk.CommerceMod/ProduceShopFurnished";

    internal static void Register(IModHelper helper)
    {
        GameStateQuery.Register("tsxwslk.CommerceMod_ProduceShopUnlocked", (_, _) =>
            MarketStock.IsCommerceFarmHost()
            && GusOrder.GetWeeklyOrders().LastReceipt is { Delivered: true }
            && GetBuilding(Game1.getFarm()) is null);

        helper.Events.World.BuildingListChanged += (_, e) =>
        {
            if (!MarketStock.IsCommerceFarmHost() || e.Location != Game1.getFarm())
                return;
            foreach (Building building in e.Added)
            {
                if (building.buildingType.Value != BuildingId || building.modData.ContainsKey(FurnishedKey)
                    || building.GetIndoors() is not GameLocation interior)
                    continue;

                // The building's IndoorItems spawns the inventory form of a chest, which can't hold stock.
                var tile = new Vector2(5, 5);
                if (!interior.objects.ContainsKey(tile))
                    interior.objects.Add(tile, new Chest(playerChest: true, tileLocation: tile));
                building.modData[FurnishedKey] = "1";
            }
        };
    }

    private static Building? GetBuilding(Farm farm) => farm.buildings.FirstOrDefault(building => building.buildingType.Value == BuildingId);

    internal static GameLocation? GetInterior(Farm farm) => GetBuilding(farm) is Building building && !building.isUnderConstruction()
        ? building.GetIndoors() : null;

    internal static bool IsOpen(GameLocation interior) => interior.modData.TryGetValue(OpenKey, out string? value) && value == "1";

    internal static void Toggle(GameLocation interior) => interior.modData[OpenKey] = IsOpen(interior) ? "0" : "1";

    internal static Point GetOutsideDoor(Farm farm) => GetBuilding(farm)!.getPointForHumanDoor() + new Point(0, 1);

    internal static Point? GetInsideDoor(GameLocation interior) => interior.warps.FirstOrDefault() is Warp warp
        ? new Point(warp.X, warp.Y - 1) : null;
}
