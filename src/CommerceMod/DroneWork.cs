using System;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private const int Radius = 5;
    private const float CooldownTolerance = 0.0001f;
    private static (Tree Tree, Vector2 Tile, Axe Axe)? markedTree;
    private static Object? markedStone;
    private static DronePickaxe? drill;
    private static float workCooldown;
    private static float beamTime;
    private static Vector2 beamEnd;
    private static Color beamColor;

    // Only used transiently on a validated stone. Keep vanilla drops, mining XP and ladders,
    // but skip the tool's melee hit and never change the farmer's tool or stamina.
    private sealed class DronePickaxe : Pickaxe
    {
        public DronePickaxe() => isEfficient.Value = true;
        public override bool isHeavyHitter() => false;
    }

    private static void RegisterWork(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Tree), nameof(Tree.performToolAction)),
            prefix: new HarmonyMethod(typeof(CompanionDrone), nameof(BeforeChop)),
            postfix: new HarmonyMethod(typeof(CompanionDrone), nameof(AfterChop)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Pickaxe), nameof(Pickaxe.DoFunction)),
            prefix: new HarmonyMethod(typeof(CompanionDrone), nameof(BeforeMining)),
            postfix: new HarmonyMethod(typeof(CompanionDrone), nameof(AfterMining)));
    }

    private static void BeforeChop(Tree __instance, out float __state) => __state = __instance.health.Value;

    private static void AfterChop(Tree __instance, Tool? t, int explosion, Vector2 tileLocation, float __state)
    {
        if (t is Axe axe && explosion == 0 && __instance.health.Value < __state && axe.getLastFarmerToUse() == Game1.player
            && axe == Game1.player.CurrentTool && flightMap != null && __instance.Location == flightMap
            && Hangar is Building h && Enabled(h, Wood) && CanChop(flightMap, __instance, tileLocation))
            markedTree = (__instance, tileLocation, axe);
    }

    private static bool CanChop(GameLocation map, Tree tree, Vector2 tile) =>
        tree.treeType.Value is "1" or "2" or "3" && tree.growthStage.Value >= 5 && tree.health.Value > 0
        && !tree.isTemporaryGreenRainTree.Value && !tree.tapped.Value && !tree.stump.Value && !tree.falling.Value
        && !map.Objects.ContainsKey(tile) && map.terrainFeatures.TryGetValue(tile, out var current) && current == tree;

    private static void BeforeMining(Pickaxe __instance, GameLocation location, int x, int y, Farmer who,
        out (Object Stone, int Health)? __state)
    {
        __state = null;
        if (location is MineShaft && location == flightMap && who == Game1.player && __instance == who.CurrentTool
            && location.Objects.TryGetValue(new Vector2(x / 64, y / 64), out var stone) && stone.IsBreakableStone())
            __state = (stone, stone.MinutesUntilReady);
    }

    private static void AfterMining((Object Stone, int Health)? __state)
    {
        if (__state is { } hit && hit.Stone.MinutesUntilReady < hit.Health && hit.Stone.MinutesUntilReady > 0
            && Hangar is Building h && Enabled(h, Mine))
            markedStone = hit.Stone;
    }

    private static void Work(Building h, GameLocation map, Farmer player, float elapsed)
    {
        beamTime -= elapsed;
        workCooldown = Math.Max(0, workCooldown - elapsed);
        Vector2 origin = player.TilePoint.ToVector2();
        if (markedTree is { } tree && (Vector2.DistanceSquared(origin, tree.Tile) > Radius * Radius || !CanChop(map, tree.Tree, tree.Tile)))
            markedTree = null;
        if (markedStone is { } stone && (Vector2.DistanceSquared(origin, stone.TileLocation) > Radius * Radius
            || !map.Objects.TryGetValue(stone.TileLocation, out var current) || current != stone))
            markedStone = null;

        if (Protect(h, map, player, elapsed) || workCooldown > CooldownTolerance)
            return;
        workCooldown = 1;
        if (Energy(h) < 2)
            return;
        if (markedTree is { } target && Enabled(h, Wood))
        {
            if (!player.Items.Contains(target.Axe) || target.Axe.getLastFarmerToUse() != player)
                markedTree = null;
            else if (ClearPath(map, origin, target.Tile))
            {
                float before = target.Tree.health.Value;
                target.Tree.performToolAction(target.Axe, 0, target.Tile);
                if (target.Tree.health.Value < before || target.Tree.falling.Value)
                    Spend(h, 2, target.Tile * 64 + new Vector2(32), Color.Gold);
                return;
            }
        }
        if (map is not MineShaft shaft || shaft.getMineArea() == MineShaft.quarryMineShaft || !Enabled(h, Mine)
            || player.Items.OfType<Pickaxe>().FirstOrDefault() is not Pickaxe pick
            || FindStone(shaft, origin) is not Object node)
            return;

        Vector2 tile = node.TileLocation;
        int health = node.MinutesUntilReady;
        drill ??= new DronePickaxe();
        drill.UpgradeLevel = pick.UpgradeLevel;
        drill.additionalPower.Value = pick.additionalPower.Value;
        drill.DoFunction(map, (int)tile.X * 64 + 32, (int)tile.Y * 64 + 32, 0, player);
        if (node.MinutesUntilReady < health || !map.Objects.ContainsKey(tile))
            Spend(h, 2, tile * 64 + new Vector2(32), Color.Cyan);
    }

    private static Object? FindStone(MineShaft map, Vector2 origin)
    {
        Object? best = null;
        int bestScore = int.MaxValue;
        for (int y = -Radius; y <= Radius; y++)
        for (int x = -Radius; x <= Radius; x++)
        {
            int distance = x * x + y * y;
            Vector2 tile = origin + new Vector2(x, y);
            if (distance > Radius * Radius || !map.Objects.TryGetValue(tile, out var node) || !node.IsBreakableStone()
                || node.TileLocation != tile)
                continue;
            int score = node == markedStone ? -1 : distance + (IsOre(node.ItemId) ? 0 : Radius * Radius + 1);
            if (score < bestScore && ClearPath(map, origin, tile))
            {
                best = node;
                bestScore = score;
            }
        }
        return best;
    }

    private static bool IsOre(string id) => id is "751" or "290" or "764" or "765" or "95" or "849" or "850"
        or "2" or "4" or "6" or "8" or "10" or "12" or "14" or "25" or "44" or "46" or "75" or "76" or "77"
        or "BasicCoalNode0" or "BasicCoalNode1";

    private static bool ClearPath(GameLocation map, Vector2 from, Vector2 to)
    {
        int steps = (int)Math.Ceiling(Vector2.Distance(from, to) * 4);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 tile = Vector2.Lerp(from, to, (float)i / steps) + new Vector2(0.5f);
            tile = tile.ToPoint().ToVector2();
            if (!map.isTileOnMap(tile) || map.getTileIndexAt((int)tile.X, (int)tile.Y, "Back") < 0
                || !map.isTilePassable(tile) || map.isWaterTile((int)tile.X, (int)tile.Y))
                return false;
        }
        return true;
    }

    private static void Spend(Building h, int cost, Vector2 end, Color color)
    {
        int energy = Energy(h);
        SetEnergy(h, energy - cost);
        if (energy >= 2 && energy - cost < 2)
            Game1.addHUDMessage(new HUDMessage(T("low")));
        beamTime = 0.16f;
        beamEnd = end;
        beamColor = color;
    }

    private static void DrawBeam(SpriteBatch b, Vector2 start)
    {
        if (beamTime <= 0)
            return;
        Vector2 end = Game1.GlobalToLocal(Game1.viewport, beamEnd);
        Vector2 delta = end - start;
        float angle = MathF.Atan2(delta.Y, delta.X);
        b.Draw(Game1.staminaRect, start, null, beamColor * 0.6f, angle, new Vector2(0, 0.5f), new Vector2(delta.Length(), 6), SpriteEffects.None, 1);
        b.Draw(Game1.staminaRect, start, null, Color.White, angle, new Vector2(0, 0.5f), new Vector2(delta.Length(), 2), SpriteEffects.None, 1);
        b.Draw(Game1.staminaRect, new Rectangle((int)end.X - 5, (int)end.Y - 5, 10, 10), beamColor);
    }
}
