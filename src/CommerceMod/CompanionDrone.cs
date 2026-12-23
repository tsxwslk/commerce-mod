using System;
using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.GameData.Buildings;
using StardewValley.Menus;

namespace CommerceMod;

// One serialized hangar owns the companion. Flight is visual only: no NPC, pathing or save type.
internal static partial class CompanionDrone
{
    internal const string HangarId = "tsxwslk.CommerceMod_DroneHangar";
    private const string Prefix = "tsxwslk.CommerceMod/Drone/";
    private const string FlyingKey = Prefix + "Flying";
    private static ITranslationHelper text = null!;
    private static Texture2D? sprite;
    private static GameLocation? flightMap;
    private static Vector2 position;
    private static float clock;
    private static Guid? demolitionPermit;

    internal static Building? Hangar => MarketStock.IsCommerceFarmHost()
        && Game1.getFarm().getBuildingByType(HangarId) is { isMoving: false } hangar && !hangar.isUnderConstruction()
        ? hangar : null;

    private static bool CanBuild() => MarketStock.IsCommerceFarmHost() && Game1.getFarm().getBuildingByType(HangarId) is null;
    private static bool Flying(Building hangar) => hangar.modData.GetValueOrDefault(FlyingKey) == "1";
    private static string T(string key, object? tokens = null) => text.Get("drone." + key, tokens);

    internal static void Register(IModHelper helper, string modId)
    {
        text = helper.Translation;
        GameStateQuery.Register("tsxwslk.CommerceMod_CanBuildDroneHangar", (_, _) => CanBuild());
        GameLocation.RegisterTileAction(HangarId, (map, _, who, tile) =>
        {
            if (!who.IsLocalPlayer || Hangar is not Building hangar || map != Game1.getFarm()
                || map.getBuildingAt(tile.ToVector2()) != hangar)
                return false;
            Open(hangar, true);
            return true;
        });
        var harmony = new Harmony(modId);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Building), nameof(Building.draw), new[] { typeof(SpriteBatch) }),
            postfix: new HarmonyMethod(typeof(CompanionDrone), nameof(DrawDock)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameLocation), nameof(GameLocation.buildStructure),
            new[] { typeof(string), typeof(BuildingData), typeof(Vector2), typeof(Farmer), typeof(Building).MakeByRefType(), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(CompanionDrone), nameof(CheckPlacement)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CarpenterMenu), nameof(CarpenterMenu.CanDemolishThis), new[] { typeof(Building) }),
            postfix: new HarmonyMethod(typeof(CompanionDrone), nameof(CheckDemolition)));
        RegisterWork(harmony);
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (MarketStock.IsCommerceFarmHost())
                sprite = helper.GameContent.Load<Texture2D>("Mods/tsxwslk.CommerceMod/CompanionDrone");
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => { sprite = null; ResetDay(); demolitionPermit = null; };
        helper.Events.GameLoop.DayEnding += (_, _) => { if (Hangar is Building hangar) RechargeOvernight(hangar); };
        helper.Events.GameLoop.DayStarted += (_, _) => { ResetDay(); demolitionPermit = null; };
        helper.Events.Player.Warped += (_, e) => { if (e.IsLocalPlayer) ResetFlight(); };
        helper.Events.GameLoop.UpdateTicked += (_, _) => Update((float)Game1.currentGameTime.ElapsedGameTime.TotalSeconds);
        helper.Events.Display.RenderedWorld += (_, e) => DrawFlight(e.SpriteBatch);
    }

    private static bool CheckPlacement(GameLocation __instance, string typeId) =>
        typeId != HangarId || (CanBuild() && __instance == Game1.getFarm());

    private static void CheckDemolition(Building? building, ref bool __result)
    {
        if (building?.buildingType.Value == HangarId)
            __result &= demolitionPermit == building.id.Value && !Flying(building) && building.GetBuildingChest("Gems")?.isEmpty() == true;
    }

    private static void ResetFlight()
    {
        flightMap = null;
        clock = 0;
        axe = null;
        drill = null;
        workTool = null;
        previewTime = 0;
        magnetRadius = 0;
        effects.Clear();
        scythe = null;
        guardTimer = 0;
    }

    private static void ResetDay()
    {
        ResetFlight();
        empCooldown = shieldCooldown = shieldTime = 0;
        Array.Clear(today);
    }

    private static void ToggleFlight(Building hangar)
    {
        if (Hangar != hangar)
            return;
        hangar.modData[FlyingKey] = Flying(hangar) ? "0" : "1";
        demolitionPermit = null;
        shieldTime = 0;
        ResetFlight();
    }

    private static void Update(float elapsed)
    {
        if (Hangar is not Building hangar || !Flying(hangar))
        {
            if (flightMap is not null)
                ResetFlight();
            return;
        }
        Farmer player = Game1.player;
        if (flightMap != player.currentLocation)
            ResetFlight();
        if (player.currentLocation is not GameLocation map || map != Game1.currentLocation || Game1.eventUp
            || player.health <= 0 || Game1.currentMinigame != null || Game1.dialogueUp || Game1.globalFade
            || Game1.isFestival() || Game1.activeClickableMenu != null || !Game1.shouldTimePass())
        {
            magnetRadius = 0;
            workTool = null;
            return;
        }

        elapsed = Math.Clamp(elapsed, 0, 0.1f);
        clock += elapsed;
        Vector2 goal = player.StandingPixel.ToVector2() + new Vector2(player.FacingDirection == 3 ? 68 : -68, -108);
        position = flightMap is null || Vector2.DistanceSquared(position, goal) > 512 * 512
            ? goal : Vector2.Lerp(position, goal, 1 - MathF.Exp(-6 * elapsed));
        flightMap = map;
        Work(hangar, map, player, elapsed);
    }

    private static void DrawFlight(SpriteBatch b)
    {
        if (flightMap is null || flightMap != Game1.currentLocation || Game1.eventUp || Game1.isFestival() || Game1.globalFade
            || Hangar is not Building hangar || !Flying(hangar))
            return;
        Vector2 center = Game1.GlobalToLocal(Game1.viewport, position);
        center.Y += MathF.Sin(clock * 3.4f) * 5;
        DrawEffects(b, center, hangar);
        DrawSprite(b, center, (int)(clock * 18) % 4, 3, Energy(hangar) <= 1000 && MathF.Sin(clock * 6) > 0 ? Color.Salmon : Color.White, 1);
    }

    private static void DrawDock(Building __instance, SpriteBatch b)
    {
        if (__instance.buildingType.Value != HangarId || __instance.isUnderConstruction() || __instance.isMoving)
            return;
        var origin = Game1.GlobalToLocal(Game1.viewport, new Vector2(__instance.tileX.Value * 64, (__instance.tileY.Value + 3) * 64));
        float depth = (__instance.tileY.Value + 3) * 64 / 10000f + 0.0001f;
        Color tint = __instance.color * __instance.alpha;
        if (!Flying(__instance))
            DrawSprite(b, origin + new Vector2(104, -64), 0, 4, tint, depth);
        float pulse = 0.5f + 0.3f * MathF.Sin((float)Game1.currentGameTime.TotalGameTime.TotalSeconds * 4);
        b.Draw(Game1.staminaRect, new Rectangle((int)origin.X + 196, (int)origin.Y - 52, 24, 4), null,
            Color.Cyan * (pulse * __instance.alpha), 0, Vector2.Zero, SpriteEffects.None, depth);
    }

    internal static void DrawSprite(SpriteBatch b, Vector2 center, int frame, float scale, Color color, float depth)
    {
        if (sprite != null)
            b.Draw(sprite, center, new Rectangle(frame * 24, 0, 24, 16), color, 0f, new Vector2(12, 8), scale, SpriteEffects.None, depth);
    }
}
