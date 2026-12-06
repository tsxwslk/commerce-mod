using System;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class PurslaneForage
{
    private const string ItemId = "(O)tsxwslk.CommerceMod_Purslane";
    private const string SpawnDayKey = "tsxwslk.CommerceMod/PurslaneSpawnDay";
    private const int MaxPlants = 5;
    private const int SearchRadius = 18;

    internal static void Register(IModHelper helper)
    {
        helper.Events.GameLoop.SaveLoaded += (_, _) => Refresh();
        helper.Events.GameLoop.DayStarted += (_, _) => Refresh();
    }

    private static void Refresh()
    {
        if (!Context.IsWorldReady || !Context.IsMainPlayer || Game1.getLocationFromName("Forest") is not GameLocation forest
            || forest.GetSeason() != Season.Summer || ItemRegistry.GetData(ItemId) is null)
            return;

        string day = Game1.Date.TotalDays.ToString(CultureInfo.InvariantCulture);
        if (forest.modData.GetValueOrDefault(SpawnDayKey) == day)
            return;

        // Anchor the patch to the forest side of the farm entrance.
        Warp? entrance = forest.warps.Where(warp => warp.TargetName == "Farm").OrderBy(warp => warp.Y).FirstOrDefault();
        if (entrance is null)
            return;

        var origin = new Point(entrance.X, entrance.Y);
        var plants = forest.objects.Pairs.Where(pair => pair.Value.IsSpawnedObject && pair.Value.QualifiedItemId == ItemId)
            .Select(pair => pair.Key).ToList();
        for (int dy = 4; dy <= SearchRadius && plants.Count < MaxPlants; dy++)
        {
            int horizontal = Math.Min(dy, SearchRadius - dy);
            for (int dx = -horizontal; dx <= horizontal && plants.Count < MaxPlants; dx++)
            {
                var tile = new Vector2(origin.X + dx, origin.Y + dy);
                if (!CanSpawnAt(forest, tile) || plants.Any(plant => Vector2.DistanceSquared(plant, tile) < 9f))
                    continue;

                var plant = ItemRegistry.Create<Object>(ItemId);
                plant.IsSpawnedObject = true;
                plant.CanBeSetDown = false;
                // These patches have their own cap, independent of the forest's random forage.
                if (forest.objects.TryAdd(tile, plant))
                    plants.Add(tile);
            }
        }
        forest.modData[SpawnDayKey] = day;
    }

    private static bool CanSpawnAt(GameLocation forest, Vector2 tile)
    {
        int x = (int)tile.X;
        int y = (int)tile.Y;
        return forest.CanItemBePlacedHere(tile) && !forest.IsNoSpawnTile(tile)
            && !forest.isWaterTile(x, y)
            && !forest.doesEitherTileOrTileIndexPropertyEqual(x, y, "Spawnable", "Back", "F")
            && forest.doesTileHaveProperty(x, y, "Type", "Back") == "Grass"
            && !forest.hasTileAt(x, y, "Front") && !forest.hasTileAt(x, y, "AlwaysFront")
            && !forest.hasTileAt(x, y, "AlwaysFront2") && !forest.hasTileAt(x, y, "AlwaysFront3")
            && !forest.isBehindBush(tile) && !forest.isBehindTree(tile)
            && !forest.warps.Any(warp => warp.X == x && warp.Y == y);
    }
}
