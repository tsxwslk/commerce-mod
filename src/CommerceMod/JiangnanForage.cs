using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class JiangnanForage
{
    internal static void Refresh()
    {
        if (Game1.season == Season.Spring && Game1.getLocationFromName("Forest") is GameLocation forest)
        {
            var area = new Rectangle(1, 1, forest.Map.Layers[0].LayerWidth - 2, forest.Map.Layers[0].LayerHeight - 2);
            Spawn(forest, "Malan", 5, 1, area);
            Spawn(forest, "Mugwort", 5, 2, area);
        }
        if (Game1.season == Season.Fall)
            Spawn(Game1.getFarm(), "Caltrop", 6, 3, new Rectangle(55, 62, 33, 21), new Rectangle(161, 101, 32, 21));
    }

    private static void Spawn(GameLocation map, string name, int limit, int salt, params Rectangle[] areas)
    {
        string key = "tsxwslk.CommerceMod/JNSpawn/" + name;
        string id = Jiangnan.ObjectPrefix + name;
        string today = Game1.Date.TotalDays.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (map.modData.GetValueOrDefault(key) == today || ItemRegistry.GetData(id) is null)
            return;
        map.modData[key] = today;
        var existing = map.objects.Pairs.Where(p => p.Value.IsSpawnedObject && p.Value.QualifiedItemId == id).Select(p => p.Key).ToList();
        var random = Utility.CreateRandom(Game1.uniqueIDForThisGame, Game1.Date.TotalDays, salt);
        foreach (Rectangle area in areas)
        {
            if (existing.Count >= limit)
                break;
            var candidates = new List<Vector2>();
            for (int x = area.Left; x < area.Right; x++)
                for (int y = area.Top; y < area.Bottom; y++)
                {
                    var tile = new Vector2(x, y);
                    // The two farm ponds have tillable dirt banks, unlike the grass in the forest.
                    if ((map is not Farm && map.doesTileHaveProperty(x, y, "Type", "Back") != "Grass")
                        || map.terrainFeatures.ContainsKey(tile) || map.isWaterTile(x, y)
                        || map.hasTileAt(x, y, "Front") || map.hasTileAt(x, y, "AlwaysFront")
                        || !NearEdge(map, x, y, name == "Mugwort") || !map.CanItemBePlacedHere(tile)
                        || map.isBehindBush(tile) || map.isBehindTree(tile) || map.IsNoSpawnTile(tile)
                        || map.warps.Any(w => Vector2.DistanceSquared(tile, new Vector2(w.X, w.Y)) < 9))
                        continue;
                    candidates.Add(tile);
                }
            int placed = 0;
            foreach (Vector2 tile in candidates.OrderBy(_ => random.Next()))
            {
                if (existing.Count >= limit || placed >= limit / areas.Length)
                    break;
                if (existing.Any(other => Vector2.DistanceSquared(other, tile) < 9))
                    continue;
                Object plant = ItemRegistry.Create<Object>(id);
                plant.IsSpawnedObject = true;
                plant.CanBeSetDown = false;
                if (map.objects.TryAdd(tile, plant))
                {
                    existing.Add(tile);
                    placed++;
                }
            }
        }
    }

    private static bool NearEdge(GameLocation map, int x, int y, bool path)
    {
        for (int dx = -3; dx <= 3; dx++)
            for (int dy = -3; dy <= 3; dy++)
                if (Math.Abs(dx) + Math.Abs(dy) <= 3 && map.isTileOnMap(x + dx, y + dy)
                    && (path ? map.doesTileHaveProperty(x + dx, y + dy, "Type", "Back") == "Dirt" : map.isWaterTile(x + dx, y + dy)))
                    return true;
        return false;
    }
}
