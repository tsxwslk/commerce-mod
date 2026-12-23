using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private static Axe? axe;
    private static DronePickaxe? drill;
    private static Tool? workTool;
    private static float workTimer;
    private static int magnetRadius;

    // Never call Axe.DoFunction over an area: that would also hit fruit trees and placed equipment.
    private sealed class DronePickaxe : Pickaxe
    {
        public DronePickaxe()
        {
            isEfficient.Value = true;
            PlayUseSounds = false;
            additionalPower.Value = 10000;
        }
        public override bool isHeavyHitter() => false;
    }

    private static void RegisterWork(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Debris), "playerInRange"),
            postfix: new HarmonyMethod(typeof(CompanionDrone), nameof(Magnet)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Farmer), nameof(Farmer.takeDamage)),
            transpiler: new HarmonyMethod(typeof(CompanionDrone), nameof(InterceptDamage)));
    }

    // Let vanilla handle flight, pickup delay, inventory space, collection and artifact rewards.
    private static void Magnet(Debris __instance, Vector2 position, Farmer farmer, ref bool __result)
    {
        if (!__result && magnetRadius > 0 && farmer == Game1.player && farmer.currentLocation == flightMap
            && __instance.DroppedByPlayerID.Value != farmer.UniqueMultiplayerID && !Game1.eventUp)
            __result = Vector2.DistanceSquared(position + new Vector2(32), farmer.StandingPixel.ToVector2()) <= magnetRadius * magnetRadius;
    }

    private static void Spend(Building h, int cost, Job job, int count = 1)
    {
        today[(int)job] += count;
        int before = Energy(h);
        SetEnergy(h, before - cost);
        int reserve = Reserve(h);
        if ((before > reserve && before - cost <= reserve) || before == cost)
            Game1.addHUDMessage(new HUDMessage(T("low")));
    }

    private static bool Due(ref float timer, float elapsed, float interval)
    {
        timer -= elapsed;
        if (timer > 0.0001f) return false;
        timer += interval;
        return true;
    }

    private static void Work(Building h, GameLocation map, Farmer player, float elapsed)
    {
        Animate(elapsed);
        Protect(h, map, player, elapsed);
        magnetRadius = Energy(h) > 0 && Enabled(h, "magnet") ? Radius(h, "magnet") * 64 : 0;
        // A switch cancels the previous job immediately. Wait a full interval before the
        // first pulse so that scrolling past an axe or hoe never clears a patch by accident.
        Tool? selected = player.CurrentTool;
        if (selected is not (Axe or Pickaxe or WateringCan or Hoe or MeleeWeapon) || Available(h) <= 0 || Game1.IsChatting || player.isRidingHorse() || player.IsSitting())
        {
            workTool = null;
            return;
        }
        Vector2 origin = player.TilePoint.ToVector2();
        if (selected is Hoe && (!Farmland(map) || !Enabled(h, "hoe") || player.isMoving() || player.UsingTool
            || !player.CanMove || Game1.fadeToBlack))
        {
            workTool = null;
            return;
        }
        float interval = selected switch { Axe => 0.8f, Pickaxe => 0.6f, Hoe => 0.75f, _ => 0.5f };
        if (workTool != selected || (selected is Hoe && plotCenter != origin))
        {
            workTool = selected;
            workTimer = interval;
            plotCenter = origin;
        }
        if (!Due(ref workTimer, elapsed, interval)) return;
        switch (selected)
        {
            case Axe when Enabled(h, Wood):
                string? woodArea = map switch
                {
                    Farm => "woodFarm", IslandWest => "woodIsland", Town => "town",
                    Forest or Woods or Mountain or Railroad or MineShaft => "wild", _ => null
                };
                if (woodArea != null && Enabled(h, woodArea)) Cut(h, map, player, origin);
                break;
            case Pickaxe when Enabled(h, Mine):
                string? mineArea = map switch
                {
                    Farm => "mineFarm", IslandWest => "mineIsland", VolcanoDungeon => "volcano",
                    Mountain or MineShaft { mineLevel: MineShaft.quarryMineShaft } => "quarry",
                    MineShaft { mineLevel: > 120 } => "skull", MineShaft => "mines", _ => null
                };
                if (mineArea != null && Enabled(h, mineArea)) Excavate(h, map, player, origin);
                break;
            case WateringCan when Farmland(map) && Enabled(h, "water"):
                Water(h, map, origin);
                break;
            case Hoe:
                Till(h, map, origin);
                workTimer = float.PositiveInfinity; // one plot per stop, not a continuous dig loop
                break;
            case MeleeWeapon blade when blade.isScythe() && Enabled(h, "scythe"):
                Reap(h, map, player, origin, blade);
                break;
        }
    }

    private static Vector2 Center(Vector2 tile) => tile * 64 + new Vector2(32);
    private static bool Natural(Object item) => (item.GetType() == typeof(Object) || item.GetType() == typeof(ColoredObject))
        && !item.bigCraftable.Value && !item.isTemporarilyInvisible
        && !item.questItem.Value && !item.IsSpawnedObject && item.heldObject.Value == null;

    private static bool AllowedTree(Building h, GameLocation map, Tree tree, Vector2 tile)
    {
        if (tree.GetType() != typeof(Tree) || tree.tapped.Value || tree.falling.Value || tree.health.Value <= 0
            || map.Objects.ContainsKey(tile) || tree.isTemporaryGreenRainTree.Value || tree.Location != map || tree.Tile != tile
            || (map is Town && tile.X < 100 && map.getTileIndexAt((int)tile.X, (int)tile.Y, "Paths") is 9 or 10 or 11))
            return false;
        string? species = tree.treeType.Value switch
        {
            "1" => "oak", "2" => "maple", "3" => "pine", "7" => "mushroom", "8" => "mahogany",
            "13" => "mystic", "6" or "9" or "10" or "11" or "12" => "special", _ => null
        };
        return species != null && Enabled(h, species) && Enabled(h, tree.stump.Value ? "stump" :
            tree.growthStage.Value switch { 0 => "seed", < 5 => "young", _ => "mature" });
    }

    private static bool NativeClump(ResourceClump c) => c.GetType() == typeof(ResourceClump)
        && c.width.Value == 2 && c.height.Value == 2 && c.health.Value > 0
        && (string.IsNullOrEmpty(c.textureName.Value) || (c.parentSheetIndex.Value == ResourceClump.quarryBoulderIndex
            && c.textureName.Value is @"TileSheets\Objects_2" or "TileSheets/Objects_2"));

    private static bool BreakClump(GameLocation map, ResourceClump c, Tool tool) =>
        map.resourceClumps.Contains(c) && c.destroy(tool, map, c.Tile) && map.resourceClumps.Remove(c);

    private static void Cut(Building h, GameLocation map, Farmer player, Vector2 origin)
    {
        int r = Radius(h, Wood), left = 10;
        bool InRange(Vector2 t) => Vector2.DistanceSquared(t, origin) <= r * r;
        axe ??= new Axe { lastUser = player, PlayUseSounds = false };
        axe.UpgradeLevel = 9; // vanilla Tree's 10 damage tier, without changing the player's axe
        void Done(Vector2 tile, int cost)
        {
            left--;
            Spend(h, cost, Job.Wood);
            Flash(h, Center(tile), Color.SpringGreen, 0, true);
        }
        foreach (var c in map.resourceClumps.ToArray())
        {
            if (left == 0) return;
            if (!InRange(c.Tile) || !NativeClump(c)) continue;
            int cost = c.parentSheetIndex.Value switch
            {
                600 when Enabled(h, "bigStump") => 8,
                602 when Enabled(h, "log") && !(map is Forest && c.Tile == new Vector2(1, 6)) => 10,
                _ => 0
            };
            if (cost > 0 && Available(h) >= cost && BreakClump(map, c, axe)) Done(c.Tile, cost);
        }
        // Snapshot before calling any game code that can mutate the collection.
        var trees = map.terrainFeatures.Pairs.Where(p => p.Value is Tree && InRange(p.Key))
            .OrderBy(p => Vector2.DistanceSquared(p.Key, origin)).ToArray();
        foreach (var (tile, feature) in trees)
        {
            if (left == 0) return;
            if (feature is not Tree tree || !AllowedTree(h, map, tree, tile)) continue;
            int cost = tree.stump.Value ? 2 : 5;
            if (Available(h) < cost) continue;
            float before = tree.health.Value;
            bool remove = tree.performToolAction(axe, 0, tile);
            if (remove) map.terrainFeatures.Remove(tile);
            if (!remove && before == tree.health.Value && !tree.falling.Value) continue;
            Done(tile, cost);
            // The falling tree must stay in the map until vanilla spawns its wood.
            if (tree.falling.Value && tree.stump.Value && Enabled(h, "stump") && Available(h) >= 2)
            {
                tree.performToolAction(axe, 0, tile);
                if (tree.health.Value <= 0) Spend(h, 2, Job.Wood);
            }
        }
        if (Enabled(h, "twig"))
            foreach (var (tile, item) in map.Objects.Pairs.Where(p => InRange(p.Key) && p.Value.IsTwig()).ToArray())
            {
                if (left == 0 || Available(h) < 1) break;
                if (ClearLitter(map, tile, item, axe)) Done(tile, 1);
            }
    }

    private static bool ClearLitter(GameLocation map, Vector2 tile, Object item, Tool tool)
    {
        if (!Natural(item) || item.TileLocation != tile || !map.Objects.TryGetValue(tile, out var current) || current != item
            || !item.performToolAction(tool)) return false;
        item.performRemoveAction();
        return map.Objects.Remove(tile);
    }
}
