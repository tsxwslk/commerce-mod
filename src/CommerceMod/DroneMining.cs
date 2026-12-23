using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private readonly record struct Node(Vector2 Tile, Object? Item, ResourceClump? Clump, int Cost)
    {
        public bool Ore => Cost == 2;
    }

    private static string? StoneType(string id, GameLocation map) => id switch
    {
        "751" or "849" => "copper", "290" or "850" => "iron", "764" or "VolcanoGoldNode" => "gold",
        "765" => "iridium", "95" => "radioactive",
        "2" or "4" or "6" or "8" or "10" or "12" or "14" or "25" or "44" or "46" => "gem",
        "75" or "76" or "77" or "819" => "geode",
        "816" or "817" or "818" or "843" or "844" or "BasicCoalNode0" or "BasicCoalNode1"
            or "VolcanoCoalNode0" or "VolcanoCoalNode1" => "otherOre",
        "343" or "450" or "668" or "670" or "845" or "846" or "847" or "32" or "34" or "36" or "38"
            or "40" or "42" or "48" or "50" or "52" or "54" or "56" or "58" or "760" or "762" => map switch
            { VolcanoDungeon => "lavaRock", MineShaft => "mineRock", _ => "rock" },
        _ => null
    };

    private static void Excavate(Building h, GameLocation map, Farmer player, Vector2 origin)
    {
        int r = Radius(h, Mine), strategy = Setting(h, "strategy", Modes, 1);
        bool InRange(Vector2 t) => Vector2.DistanceSquared(t, origin) <= r * r
            && (map is not Mountain || new Rectangle(106, 13, 22, 22).Contains(t.ToPoint()));
        bool crates = strategy != 2 && map is (MineShaft or VolcanoDungeon) && Enabled(h, "crates");
        var nodes = new Dictionary<Vector2, Node>();
        foreach (var (tile, item) in map.Objects.Pairs)
        {
            if (!InRange(tile) || item.TileLocation != tile) continue;
            if (crates && item.GetType() == typeof(BreakableContainer) && item.Location == map
                && !item.questItem.Value && !item.isTemporarilyInvisible && item.heldObject.Value == null
                && item.ItemId is BreakableContainer.barrelId or BreakableContainer.frostBarrelId
                    or BreakableContainer.darkBarrelId or BreakableContainer.desertBarrelId
                    or BreakableContainer.volcanoBarrelId or BreakableContainer.waterBarrelId)
            {
                nodes[tile] = new Node(tile, item, null, 1);
                continue;
            }
            if (!item.IsBreakableStone() || !Natural(item)
                || StoneType(item.ItemId, map) is not string key || !Enabled(h, key)) continue;
            bool ore = key is not ("rock" or "mineRock" or "lavaRock");
            if (!ore && strategy == 2) continue;
            nodes[tile] = new Node(tile, item, null, ore ? 2 : 1);
        }
        if (strategy != 2 && Enabled(h, "boulder"))
            foreach (var c in map.resourceClumps)
                if (NativeClump(c) && InRange(c.Tile) && c.parentSheetIndex.Value is 148 or 672 or 752 or 754 or 756 or 758)
                    nodes[c.Tile] = new Node(c.Tile, null, c, 5);
        if (nodes.Count == 0) return;

        drill ??= new DronePickaxe { lastUser = player };
        int left = 60, budget = Available(h), spent = 0;
        var hits = new List<Node>(49);
        for (int wave = 0; wave < 3 && left > 0 && spent < budget && nodes.Count > 0; wave++)
        {
            Vector2 focus = Densest(nodes, origin, strategy == 1);
            hits.Clear();
            foreach (var node in nodes.Values)
                if (Vector2.DistanceSquared(node.Tile, focus) <= 16) hits.Add(node);
            if (strategy == 1) hits.Sort((a, b) => b.Ore.CompareTo(a.Ore));
            int before = left;
            foreach (var node in hits)
            {
                nodes.Remove(node.Tile); // overlapping waves never hit a resource twice
                if (node.Cost > budget - spent) continue;
                if (node.Clump != null)
                {
                    if (!BreakClump(map, node.Clump, drill)) continue;
                }
                else
                {
                    if (!map.Objects.TryGetValue(node.Tile, out var current) || current != node.Item) continue;
                    if (current is BreakableContainer barrel)
                    {
                        // Only invoke this container's drop callback, never a map explosion or a chest action.
                        if (!barrel.onExplosion(player)) continue;
                        map.Objects.Remove(node.Tile);
                    }
                    else
                        drill.DoFunction(map, (int)node.Tile.X * 64 + 32, (int)node.Tile.Y * 64 + 32, 0, player);
                    if (map.Objects.ContainsKey(node.Tile)) continue;
                }
                spent += node.Cost;
                if (--left == 0) break;
            }
            if (before != left) Flash(h, Center(focus), Color.Orange, 4, true);
        }
        if (spent > 0)
        {
            Spend(h, spent, Job.Mine, 60 - left);
            Sound(h, "stoneCrack");
        }
    }

    // Fixed-size neighborhood instead of comparing every pair in a large mine.
    private static Vector2 Densest(Dictionary<Vector2, Node> nodes, Vector2 origin, bool preferOre)
    {
        Vector2 best = origin;
        int high = 0;
        foreach (var center in nodes.Keys)
        {
            int score = 0;
            for (int y = -4; y <= 4; y++)
            for (int x = -4; x <= 4; x++)
                if (x * x + y * y <= 16 && nodes.TryGetValue(center + new Vector2(x, y), out var node))
                    score += preferOre && node.Ore ? 50 : 1;
            if (score > high || score == high && Vector2.DistanceSquared(center, origin) < Vector2.DistanceSquared(best, origin))
            {
                best = center;
                high = score;
            }
        }
        return best;
    }
}
