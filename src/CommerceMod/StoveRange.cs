using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using Object = StardewValley.Object;
using static CommerceMod.RestaurantKitchen;

namespace CommerceMod;

// Three native tiles for collision, pathfinding and save sync. Only the center owns a queue.
internal static class StoveRange
{
    private const string Part = "tsxwslk.CommerceMod/StovePart";
    private static readonly string[] Sections = { "left", "center", "right" };

    internal static void Register(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Object), nameof(Object.performRemoveAction)),
            prefix: new HarmonyMethod(typeof(StoveRange), nameof(RemoveSections)));
        harmony.Patch(AccessTools.Method(typeof(Object), nameof(Object.canBePlacedHere)),
            postfix: new HarmonyMethod(typeof(StoveRange), nameof(CheckFootprint)));
        harmony.Patch(AccessTools.Method(typeof(Object), nameof(Object.draw),
            new[] { typeof(SpriteBatch), typeof(int), typeof(int), typeof(float) }),
            prefix: new HarmonyMethod(typeof(StoveRange), nameof(Draw)));
    }

    private static bool Fits(GameLocation room, Vector2 center)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            var tile = center + dx * Vector2.UnitX;
            if (room.objects.ContainsKey(tile) || !room.CanItemBePlacedHere(tile))
                return false;
        }
        return true;
    }

    private static void CheckFootprint(Object __instance, GameLocation l, Vector2 tile, bool showError, ref bool __result)
    {
        if (!__result || __instance.QualifiedItemId != Stove)
            return;
        bool restaurant = IsRestaurant(l);
        __result = restaurant && Fits(l, tile);
        if (!__result && showError)
            Game1.showRedMessage(Text.Get(restaurant ? "kitchen.space" : "kitchen.location"));
    }

    internal static bool Place(GameLocation room, Vector2 center)
    {
        if (!Fits(room, center))
        {
            Game1.showRedMessage(Text.Get("kitchen.space"));
            return false;
        }
        for (int i = 0; i < Sections.Length; i++)
        {
            var part = ItemRegistry.Create<Object>(Stove);
            part.modData[Part] = Sections[i];
            room.objects.Add(center + (i - 1) * Vector2.UnitX, part);
        }
        room.playSound("hammer");
        return true;
    }

    // Unmarked stoves in old saves stay compact until the player chooses to re-place them.
    internal static Object? Center(Object part)
    {
        if (!part.modData.TryGetValue(Part, out string section) || section == "center")
            return part;
        var tile = part.TileLocation + (section == "left" ? Vector2.UnitX : -Vector2.UnitX);
        return part.Location?.objects.TryGetValue(tile, out var center) == true && center.QualifiedItemId == Stove
            && center.modData.GetValueOrDefault(Part) == "center" ? center : null;
    }

    private static void RemoveSections(Object __instance)
    {
        if (__instance.QualifiedItemId != Stove || __instance.Location is null || !__instance.modData.ContainsKey(Part)
            || Center(__instance) is not { } center)
            return;
        var room = center.Location;
        var origin = center.TileLocation;
        // Leave the struck tile to the original tool action, which drops one stove.
        for (int i = 0; i < Sections.Length; i++)
        {
            var tile = origin + (i - 1) * Vector2.UnitX;
            if (room.objects.TryGetValue(tile, out var other) && other != __instance && other.QualifiedItemId == Stove
                && other.modData.GetValueOrDefault(Part) == Sections[i])
                room.objects.Remove(tile);
        }
    }

    private static bool Draw(Object __instance, SpriteBatch spriteBatch, int x, int y, float alpha)
    {
        if (!__instance.bigCraftable.Value || __instance.QualifiedItemId != Stove)
            return true;
        // Vanilla drawPlacementBounds already draws the middle square and resolves controller placement.
        if (ReferenceEquals(__instance, Game1.player.ActiveObject))
        {
            bool valid = Utility.playerCanPlaceItemHere(Game1.currentLocation, __instance, x * 64, y * 64, Game1.player);
            for (int dx = -1; dx <= 1; dx += 2)
                spriteBatch.Draw(Game1.mouseCursors, Game1.GlobalToLocal(Game1.viewport, new Vector2(x + dx, y) * 64),
                    new Rectangle(valid ? 194 : 210, 388, 16, 16), Color.White, 0, Vector2.Zero, 4, SpriteEffects.None, 0.01f);
        }
        else if (!__instance.modData.TryGetValue(Part, out string section))
            return true;
        else if (section != "center")
            return false;

        int frame = __instance.showNextIndex.Value ? 1 + (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 180 % 4) : 0;
        var position = Game1.GlobalToLocal(Game1.viewport, new Vector2(x - 1, y - 1) * 64);
        spriteBatch.Draw(Game1.content.Load<Texture2D>("Mods/tsxwslk.CommerceMod/Range"), position,
            new Rectangle(frame * 48, 0, 48, 32), Color.White * alpha, 0, Vector2.Zero, 4, SpriteEffects.None,
            ((y + 1) * 64 - 24) / 10000f + x * 0.00001f);
        return false;
    }
}
