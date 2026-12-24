using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private static Vector2 plotCenter;
    private static MeleeWeapon? scythe;
    private static bool Farmland(GameLocation map) => map is Farm or IslandWest || map.IsGreenhouse;

    private static IEnumerable<Vector2> Plot(Vector2 center, int size)
    {
        for (int y = -size / 2; y <= size / 2; y++)
        for (int x = -size / 2; x <= size / 2; x++)
            yield return center + new Vector2(x, y);
    }

    private static bool Tillable(GameLocation map, Vector2 tile) => map.isTileOnMap(tile)
        && !map.terrainFeatures.ContainsKey(tile) && !map.Objects.ContainsKey(tile)
        && map.doesTileHaveProperty((int)tile.X, (int)tile.Y, "Diggable", "Back") != null
        && !map.IsTileBlockedBy(tile, CollisionMask.All & ~CollisionMask.Farmers);

    private static void Till(Building h, GameLocation map, Vector2 center)
    {
        int n = 0, size = HoeSize(h), budget = Available(h);
        foreach (var tile in Plot(center, size))
        {
            if (n >= budget) break;
            if (!Tillable(map, tile) || !map.makeHoeDirt(tile)) continue;
            n++;
            Game1.stats.DirtHoed++;
            map.checkForBuriedItem((int)tile.X, (int)tile.Y, false, false, Game1.player);
        }
        if (n > 0)
        {
            Spend(h, n, Job.Hoe, n);
            Flash(h, Center(center), Color.SandyBrown, size / 2f);
            Sound(h, "hoeHit");
        }
    }

    private static void DrawPlot(SpriteBatch b, Building h)
    {
        if (workTool is not Hoe || Game1.player.CurrentTool != workTool || !float.IsFinite(workTimer)
            || flightMap == null || !Context.IsPlayerFree || Game1.player.TilePoint.ToVector2() != plotCenter) return;
        int budget = Available(h);
        foreach (var tile in Plot(plotCenter, HoeSize(h)))
        {
            Color tint = flightMap.terrainFeatures.TryGetValue(tile, out var feature) && feature is HoeDirt
                ? Color.DodgerBlue : budget > 0 && Tillable(flightMap, tile) ? Color.LimeGreen : Color.Red;
            if (tint == Color.LimeGreen) budget--;
            Vector2 p = Game1.GlobalToLocal(Game1.viewport, tile * 64);
            b.Draw(Game1.staminaRect, new Rectangle((int)p.X + 2, (int)p.Y + 2, 60, 60), tint * 0.42f);
        }
    }

    private const string MowCue = "swordswipe";
    private static int mowRadius;
    private static Vector2[] mowOffsets = Array.Empty<Vector2>();

    // Sort offsets only when the radius changes. Plot's row order breaks distance ties
    // consistently, regardless of the insertion order of objects and terrain features.
    private static Vector2[] MowOffsets(int radius)
    {
        if (mowRadius != radius)
        {
            mowOffsets = Plot(Vector2.Zero, 2 * radius + 1)
                .Where(offset => offset.LengthSquared() <= radius * radius)
                .OrderBy(offset => offset.LengthSquared()).ToArray();
            mowRadius = radius;
        }
        return mowOffsets;
    }

    private static void Reap(Building h, GameLocation map, Farmer player, Vector2 origin, MeleeWeapon held)
    {
        bool inMine = map is MineShaft or VolcanoDungeon;
        if (!inMine && !Farmland(map) && map is not (Forest or Mountain or Woods or Railroad or Beach or Town)) return;
        int n = 0, budget = Math.Min(20, Available(h)), r = Radius(h, "harvest");
        // Never change the selected weapon's lastUser or trigger a melee swing.
        if (scythe?.ItemId != held.ItemId)
            scythe = new MeleeWeapon(held.ItemId) { lastUser = player, PlayUseSounds = false };
        bool weeds = Enabled(h, "weeds"), pasture = Enabled(h, "pasture"), blue = Enabled(h, "blueGrass");
        bool cave = inMine && Enabled(h, "caveGrass");
        bool cutGrass = pasture || blue || cave;
        foreach (var offset in weeds || cutGrass ? MowOffsets(r) : Array.Empty<Vector2>())
        {
            if (n >= budget) break;
            Vector2 tile = origin + offset;
            if (map.Objects.TryGetValue(tile, out var item))
            {
                if (!weeds || !item.IsWeeds() || !ClearLitter(map, tile, item, scythe)) continue;
            }
            else
            {
                if (!cutGrass || !map.terrainFeatures.TryGetValue(tile, out var feature)
                    || feature is not Grass grass || grass.GetType() != typeof(Grass) || grass.Location != map
                    || grass.numberOfWeeds.Value <= 0) continue;
                bool allowed = grass.grassType.Value switch
                {
                    Grass.springGrass => pasture, Grass.blueGrass => blue,
                    Grass.caveGrass or Grass.frostGrass or Grass.lavaGrass or Grass.caveGrass2 => cave,
                    _ => false
                };
                if (!allowed) continue;
                // Resolve one whole patch using the selected scythe's native hay chance and silo routing.
                grass.numberOfWeeds.Value = 0;
                if (!grass.TryDropItemsOnCut(scythe, addAnimation: false)) continue;
                map.terrainFeatures.Remove(tile);
            }
            n++;
            Flash(h, Center(tile), Color.SpringGreen, 0.5f);
        }
        if (n > 0)
        {
            Spend(h, n, Job.Mow, n);
            Sound(h, MowCue);
        }
        if (!inMine && Enabled(h, "harvest")) Harvest(h, map, player, origin);
    }

    private static void Water(Building h, GameLocation map, Vector2 origin)
    {
        int r = Radius(h, "water"), limit = Math.Min(100, Available(h));
        if (limit <= 0) return;
        var dry = map.terrainFeatures.Pairs.Where(p => Vector2.DistanceSquared(p.Key, origin) <= r * r
            && p.Value is HoeDirt { state.Value: 0 } soil && (soil.crop == null || soil.needsWatering())
            && !soil.paddyWaterCheck()).OrderBy(p => ((HoeDirt)p.Value).crop == null)
            .ThenBy(p => Vector2.DistanceSquared(p.Key, origin)).Take(limit).ToArray();
        if (dry.Length == 0) return;
        foreach (var (_, feature) in dry)
        {
            var soil = (HoeDirt)feature;
            soil.state.Value = 1;
            soil.updateNeighbors();
        }
        Spend(h, dry.Length, Job.Water, dry.Length);
        foreach (var p in dry.Take(8)) Flash(h, Center(p.Key), Color.DeepSkyBlue, 1.5f);
        Sound(h, "wateringCan");
    }

    private static bool CanHarvest(Building h, GameLocation map, Vector2 tile, HoeDirt soil)
    {
        if (!soil.readyForHarvest() || soil.crop is not Crop crop || crop.forageCrop.Value
            || !Enabled(h, crop.RegrowsAfterHarvest() ? "regrow" : "single")) return false;
        var data = ItemRegistry.GetData(crop.indexOfHarvest.Value);
        if (data == null) return false;
        return FlowerAllowed(h, map, tile, data.Category);
    }

    private static bool FlowerAllowed(Building h, GameLocation map, Vector2 tile, int category)
    {
        if (category != Object.flowersCategory) return true;
        if (!Enabled(h, "flowers")) return false;
        if (!Enabled(h, "bees")) return true;
        // Only probe the nearby square, not every machine on the farm for each blooming plant.
        foreach (var neighbor in Plot(tile, 11))
            if (map.Objects.TryGetValue(neighbor, out var machine) && machine.QualifiedItemId == "(BC)10") return false;
        return true;
    }

    private static void Harvest(Building h, GameLocation map, Farmer player, Vector2 origin)
    {
        int limit = Math.Min(20, Available(h)), n = 0, r = Radius(h, "harvest");
        if (limit <= 0 || player.isInventoryFull()) return;
        bool Nearby(Vector2 t) => Vector2.DistanceSquared(t, origin) <= r * r;
        if (Farmland(map))
        {
            foreach (var (tile, feature) in map.terrainFeatures.Pairs.Where(p => Nearby(p.Key) && p.Value is HoeDirt or FruitTree).ToArray())
            {
                if (n >= limit || player.isInventoryFull()) break;
                int firstDrop = map.debris.Count;
                if (feature is FruitTree tree && Enabled(h, "fruit") && tree.fruit.Count > 0 && !tree.stump.Value)
                {
                    tree.shake(tile, true);
                    if (tree.fruit.Count > 0) continue;
                }
                else if (feature is HoeDirt soil && CanHarvest(h, map, tile, soil))
                {
                    // Scythe path gives vanilla quality, XP and regrowth without freezing the farmer's movement.
                    if (soil.crop.harvest((int)tile.X, (int)tile.Y, soil, isForcedScytheHarvest: true))
                    {
                        if (map is IslandLocation && Game1.random.NextDouble() < 0.05)
                            player.team.RequestLimitedNutDrops("IslandFarming", map, (int)tile.X * 64, (int)tile.Y * 64, 5);
                        soil.destroyCrop(false);
                    }
                    else if (soil.readyForHarvest()) continue;
                }
                else continue;
                // Settle only newly generated single item drops before checking capacity for the next plant.
                for (int i = map.debris.Count - 1; i >= firstDrop; i--)
                {
                    Debris drop = map.debris[i];
                    if (drop.item is not Item item || drop.Chunks.Count != 1) continue;
                    if (feature is FruitTree) item.Quality = drop.itemQuality;
                    if (player.couldInventoryAcceptThisItem(item) && drop.collect(player))
                        map.debris.RemoveAt(i);
                }
                n++;
                Flash(h, Center(tile), Color.Gold, 0.7f);
            }
        }
        if (Enabled(h, "forage"))
        {
            foreach (var (tile, obj) in map.Objects.Pairs.Where(p => Nearby(p.Key) && p.Value.IsSpawnedObject).ToArray())
            {
                if (n >= limit || player.isInventoryFull()) break;
                if (obj.isTemporarilyInvisible || !obj.isForage() || obj.questItem.Value || obj.bigCraftable.Value || obj.GetType() != typeof(Object)
                    || !FlowerAllowed(h, map, tile, obj.Category)) continue;
                var random = Utility.CreateDaySaveRandom(tile.X, tile.Y * 777f);
                Item item = obj.getOne();
                item.Quality = map.GetHarvestSpawnedObjectQuality(player, true, tile, random);
                if (!player.addItemToInventoryBool(item)) continue;
                map.OnHarvestedForage(player, obj);
                Game1.stats.ItemsForaged++;
                if (player.professions.Contains(13) && random.NextDouble() < 0.2 && player.addItemToInventoryBool(item.getOne()))
                    player.gainExperience(2, 7);
                map.Objects.Remove(tile);
                n++;
                Flash(h, Center(tile), Color.Gold, 0.7f);
            }
        }
        if (n > 0)
        {
            Spend(h, n, Job.Harvest, n);
            Sound(h, "harvest");
        }
    }
}
