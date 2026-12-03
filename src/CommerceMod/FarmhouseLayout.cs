using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Extensions;
using StardewValley.Locations;
using StardewValley.Objects;

namespace CommerceMod;

internal static class FarmhouseLayout
{
    private const string UpdatedKey = "tsxwslk.CommerceMod/FarmhouseLayoutUpdated";
    private const string FurnishedKey = "tsxwslk.CommerceMod/StarterFarmhouseFurnished";

    internal static void FurnishStarterHouse()
    {
        if (!MarketStock.IsCommerceFarmHost() || Utility.getHomeOfFarmer(Game1.player) is not FarmHouse house
            || house.upgradeLevel != 0 || house.modData.ContainsKey(FurnishedKey))
            return;

        // The game adds the bed and seed gift to custom farmhouses. These are the standard farm's other furnishings.
        var furnishings = new (string Id, Point Tile)[]
        {
            ("(F)1120", new Point(5, 4)),
            ("(F)1376", new Point(1, 10)),
            ("(F)0", new Point(4, 4)),
            ("(F)1466", new Point(1, 4)),
            ("(F)1614", new Point(3, 1)),
            ("(F)1618", new Point(6, 8)),
            ("(F)1602", new Point(5, 1)),
            ("(F)1792", house.getFireplacePoint())
        };

        foreach (var (id, tile) in furnishings)
        {
            if (house.furniture.Any(item => item.QualifiedItemId == id || item.heldObject.Value?.QualifiedItemId == id))
                continue;

            Furniture furniture = ItemRegistry.Create<Furniture>(id).SetPlacement(tile);
            var footprint = new Rectangle(tile.X, tile.Y, furniture.getTilesWide(), furniture.getTilesHigh());
            if (footprint.GetPoints().Any(point => !house.isTileOnMap(point)
                || house.IsTileOccupiedBy(point.ToVector2(), CollisionMask.Objects | CollisionMask.Furniture)))
                continue;

            if (id == "(F)1120" && !house.furniture.Any(item => item.QualifiedItemId == "(F)1364"
                || item.heldObject.Value?.QualifiedItemId == "(F)1364"))
                furniture.SetHeldObject(ItemRegistry.Create<Furniture>("(F)1364"));
            house.furniture.Add(furniture);
        }

        house.modData[FurnishedKey] = "1";
    }

    internal static void UpdateExistingSave(IMonitor monitor)
    {
        if (!Context.IsMainPlayer || Game1.GetFarmTypeID() != ModEntry.CommerceFarmId)
            return;

        Farm farm = Game1.getFarm();
        if (farm.modData.ContainsKey(UpdatedKey)
            || !farm.TryGetMapPropertyAs("FarmHouseEntry", out Point farmhouseEntry, false)
            || !farm.TryGetMapPropertyAs("PetBowlLocation", out Point petBowlTile, false))
            return;

        if (farm.GetMainFarmHouse() is Building house)
        {
            Point houseTile = new(house.tileX.Value, house.tileY.Value);
            Point doorOffset = house.humanDoor.Value + new Point(0, 1);
            Point mailboxOffset = farm.GetMainMailboxPosition() - houseTile;
            MoveFromOldDefault(farm, house, new Point(59, 12), farmhouseEntry - doorOffset, monitor,
                doorOffset, mailboxOffset);
        }

        Building? bowl = farm.buildings.FirstOrDefault(building => building is PetBowl
            && building.tileX.Value == 53 && building.tileY.Value == 7);
        if (bowl is not null)
            MoveFromOldDefault(farm, bowl, new Point(53, 7), petBowlTile, monitor);

        farm.modData[UpdatedKey] = "1";
    }

    private static void MoveFromOldDefault(Farm farm, Building building, Point oldTile, Point newTile,
        IMonitor monitor, params Point[] accessTiles)
    {
        if (building.tileX.Value != oldTile.X || building.tileY.Value != oldTile.Y || oldTile == newTile)
            return;

        var requiredTiles = new HashSet<Point>(accessTiles);
        requiredTiles.UnionWith(new Rectangle(0, 0, building.tilesWide.Value, building.tilesHigh.Value).GetPoints());
        foreach (var placement in building.GetAdditionalPlacementTiles())
            requiredTiles.UnionWith(placement.TileArea.GetPoints());

        // Check the full destination before using the native move, which can clear tiles during placement.
        foreach (Point offset in requiredTiles)
        {
            Point point = newTile + offset;
            Vector2 tile = point.ToVector2();
            if (!farm.isTileOnMap(point) || !farm.isTilePassable(tile) || farm.isWaterTile(point.X, point.Y)
                || farm.IsTileOccupiedBy(tile, CollisionMask.All & ~CollisionMask.Buildings)
                || farm.buildings.Any(other => other != building && (other.occupiesTile(tile) || !other.isTilePassable(tile))))
            {
                monitor.Log($"Kept the existing {building.buildingType.Value} in place because its new location is occupied.", LogLevel.Info);
                return;
            }
        }

        if (farm.buildStructure(building, newTile.ToVector2(), Game1.player, skipSafetyChecks: true))
            farm.OnBuildingMoved(building);
    }
}
