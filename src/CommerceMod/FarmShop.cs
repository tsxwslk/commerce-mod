using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Menus;
using StardewValley.Objects;

namespace CommerceMod;

internal static class FarmShop
{
    // Keep the original building ID and mod-data keys for existing stores.
    private const string BuildingId = "tsxwslk.CommerceMod_ProduceShop";
    private const string UpgradedBuildingId = "tsxwslk.CommerceMod_LargeShop";
    private const int MaxShops = 2;
    private const string OpenKey = "tsxwslk.CommerceMod/ProduceShopOpen";
    private const string FurnishedKey = "tsxwslk.CommerceMod/ProduceShopFurnished";

    internal static void Register(IModHelper helper, string modId)
    {
        GameStateQuery.Register("tsxwslk.CommerceMod_ShopUnlocked", (_, _) =>
            MarketStock.IsCommerceFarmHost()
            && GusOrder.GetWeeklyOrders().LastReceipt is { Delivered: true }
            && GetBuildings(Game1.getFarm()).Count() < MaxShops);
        GameStateQuery.Register("tsxwslk.CommerceMod_ShopUpgradeUnlocked", (_, _) => MarketStock.IsCommerceFarmHost());

        new Harmony(modId).Patch(
            AccessTools.Method(typeof(CarpenterMenu), nameof(CarpenterMenu.GetInitialBuildingPlacementViewport)),
            prefix: new HarmonyMethod(typeof(FarmShop), nameof(FocusUpgradeTarget)),
            postfix: new HarmonyMethod(typeof(FarmShop), nameof(ClearUpgradeFocus)));

        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (!MarketStock.IsCommerceFarmHost())
                return;
            foreach (Building building in GetBuildings(Game1.getFarm()))
                building.updateInteriorWarps();
        };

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

    private static void FocusUpgradeTarget(CarpenterMenu __instance, GameLocation location, out bool __state)
    {
        __state = false;
        if (__instance.TargetViewportCenterOnTile.HasValue || __instance.Blueprint is not CarpenterMenu.BlueprintEntry blueprint
            || (blueprint.Id != UpgradedBuildingId && !FarmRestaurant.IsUpgrade(blueprint.Id))
            || __instance.Action is not (CarpenterMenu.CarpentryAction.None or CarpenterMenu.CarpentryAction.Upgrade)
            || !MarketStock.IsCommerceFarmHost() || location != Game1.getFarm())
            return;

        Building? shop = location.buildings.FirstOrDefault(building => building.buildingType.Value == blueprint.UpgradeFrom
            && !building.isMoving && !building.isUnderConstruction(ignoreUpgrades: false));
        if (shop is null)
            return;

        __instance.TargetViewportCenterOnTile = new Vector2(shop.tileX.Value + shop.tilesWide.Value / 2,
            shop.tileY.Value + shop.tilesHigh.Value / 2);
        __state = true;
    }

    private static void ClearUpgradeFocus(CarpenterMenu __instance, bool __state)
    {
        if (__state)
            __instance.TargetViewportCenterOnTile = null;
    }

    internal static IEnumerable<Building> GetBuildings(Farm farm) => farm.buildings.Where(IsShop);

    internal static bool IsShop(Building? building) => building is not null && IsShopBlueprint(building.buildingType.Value);

    internal static bool IsShopBlueprint(string id) => id is BuildingId or UpgradedBuildingId;

    internal static GameLocation? GetInterior(Building building) => !building.isUnderConstruction(ignoreUpgrades: false) ? building.GetIndoors() : null;

    internal static bool IsOpen(GameLocation interior) => BusinessHours.IsOpen(interior, interior.modData.GetValueOrDefault(OpenKey) == "1");

    internal static void Toggle(GameLocation interior) => interior.modData[OpenKey] = interior.modData.GetValueOrDefault(OpenKey) == "1" ? "0" : "1";

    internal static Point GetOutsideDoor(Building building) => building.getPointForHumanDoor() + new Point(0, 1);

    internal static Point? GetInsideDoor(GameLocation interior) => interior.warps.FirstOrDefault() is Warp warp
        ? new Point(warp.X, warp.Y - 1) : null;
}
