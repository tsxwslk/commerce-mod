using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Machines;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class GardenProcessing
{
    private const string FlowerPrefix = "tsxwslk.CommerceMod_Garden";
    private const string DriedPrefix = "(O)tsxwslk.CommerceMod_Dried";
    private const string DriedFlower = "(O)Cornucopia_DriedFlower";
    internal const string DryingRack = "(BC)Cornucopia_DryingRack";
    internal const string Alembic = "(BC)Cornucopia_Alembic";
    internal const string EssentialOil = "(O)Cornucopia_EssentialOil";
    private static ITranslationHelper translation = null!;
    internal enum Tier { Value, Standard, Premium, Rare }
    internal sealed record Variety(string Name, Season Season, Tier Tier)
    {
        internal string FlowerId => "(O)" + FlowerPrefix + Name;
        internal string SeedId => FlowerId + "Seeds";
    }

    internal static readonly Variety[] Varieties =
    {
        new("BabysBreath", Season.Spring, Tier.Value),
        new("ForgetMeNot", Season.Spring, Tier.Value),
        new("Snapdragon", Season.Spring, Tier.Standard),
        new("Anemone", Season.Spring, Tier.Premium),
        new("Viola", Season.Spring, Tier.Value),
        new("Cornflower", Season.Spring, Tier.Value),
        new("ChinaPink", Season.Spring, Tier.Standard),
        new("Marguerite", Season.Spring, Tier.Standard),
        new("Bellflower", Season.Spring, Tier.Standard),
        new("JuicyTerrazza", Season.Spring, Tier.Premium),
        new("Foxglove", Season.Spring, Tier.Premium),
        new("MayBells", Season.Spring, Tier.Rare),
        new("Lisianthus", Season.Summer, Tier.Premium),
        new("Zinnia", Season.Summer, Tier.Value),
        new("Plumbago", Season.Summer, Tier.Standard),
        new("GlobeAmaranth", Season.Summer, Tier.Standard),
        new("Daylily", Season.Summer, Tier.Value),
        new("Canna", Season.Summer, Tier.Value),
        new("Gardenia", Season.Summer, Tier.Standard),
        new("Gladiolus", Season.Summer, Tier.Standard),
        new("Tuberose", Season.Summer, Tier.Standard),
        new("EndlessSummer", Season.Summer, Tier.Premium),
        new("Hollyhock", Season.Summer, Tier.Premium),
        new("Anthurium", Season.Summer, Tier.Rare),
        new("Strawflower", Season.Fall, Tier.Standard),
        new("Cockscomb", Season.Fall, Tier.Standard),
        new("Cosmos", Season.Fall, Tier.Value),
        new("Gentian", Season.Fall, Tier.Premium),
        new("Scabiosa", Season.Fall, Tier.Value),
        new("Aster", Season.Fall, Tier.Value),
        new("RoseOfSharon", Season.Fall, Tier.Standard),
        new("CottonRose", Season.Fall, Tier.Standard),
        new("RedHotPoker", Season.Fall, Tier.Standard),
        new("SpiderLily", Season.Fall, Tier.Premium),
        new("BirdOfParadise", Season.Fall, Tier.Rare),
        new("PincushionProtea", Season.Fall, Tier.Rare),
        new("Snowdrop", Season.Winter, Tier.Standard),
        new("Poinsettia", Season.Winter, Tier.Premium),
        new("Amaryllis", Season.Winter, Tier.Premium),
        new("PussyWillow", Season.Winter, Tier.Standard),
        new("Primula", Season.Winter, Tier.Value),
        new("Cineraria", Season.Winter, Tier.Value),
        new("Cyclamen", Season.Winter, Tier.Standard),
        new("ChineseNarcissus", Season.Winter, Tier.Standard),
        new("Hellebore", Season.Winter, Tier.Standard),
        new("Wintersweet", Season.Winter, Tier.Premium),
        new("CallaLily", Season.Winter, Tier.Premium),
        new("Clivia", Season.Winter, Tier.Rare),
    };
    internal static readonly string[] Seeds = Varieties.Select(v => v.SeedId).ToArray();
    internal static readonly string[] Flowers = Varieties.Select(v => v.FlowerId).ToArray();
    private static readonly Dictionary<string, string> DriedIds = Varieties.ToDictionary(
        v => FlowerPrefix + v.Name, v => DriedPrefix + v.Name, StringComparer.Ordinal);

    internal static void Register(IModHelper helper, string modId)
    {
        translation = helper.Translation;
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => GardenMarket.Reset();
        helper.Events.Content.AssetsInvalidated += (_, e) =>
        {
            if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo("Data/Machines") || name.IsEquivalentTo("Data/Objects")
                || name.IsEquivalentTo("Data/Characters")))
                GardenMarket.Reset();
        };
        helper.Events.Content.AssetRequested += (_, e) =>
        {
            if (e.NameWithoutLocale.IsEquivalentTo("Data/Machines"))
                e.Edit(asset => AddDryingRules(asset.AsDictionary<string, MachineData>().Data), AssetEditPriority.Late + 1);
        };

        helper.Events.GameLoop.GameLaunched += (_, _) =>
        {
            if (helper.ModRegistry.IsLoaded("Cornucopia.ArtisanMachines"))
                ApplyCornucopiaPatches(new Harmony(modId));
        };
    }

    private static void ApplyCornucopiaPatches(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Object), nameof(Object.TryApplyFairyDust)),
            postfix: new HarmonyMethod(typeof(GardenProcessing), nameof(FinishRack)));
        harmony.Patch(AccessTools.Method(typeof(Object), "loadDisplayName"),
            postfix: new HarmonyMethod(typeof(GardenProcessing), nameof(ShowDriedName)));
        // Extra Machine Config creates ColoredObjects. Ordinary objects also occur in older saves.
        foreach (Type type in new[] { typeof(Object), typeof(ColoredObject) })
        {
            harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Object.drawInMenu)),
                prefix: new HarmonyMethod(typeof(GardenProcessing), nameof(DrawDriedIcon)));
            harmony.Patch(AccessTools.DeclaredMethod(type, nameof(Object.drawWhenHeld)),
                prefix: new HarmonyMethod(typeof(GardenProcessing), nameof(DrawHeldDriedFlower)));
        }
    }

    private static void FinishRack(Object __instance, bool probe, bool __result)
    {
        // Vanilla schedules minutesElapsed(10) after the sparkle. Rain can block the subtraction,
        // but the same callback still handles harvest readiness when the timer is already zero.
        if (__result && !probe && __instance.QualifiedItemId == DryingRack && __instance.heldObject.Value is not null)
            __instance.MinutesUntilReady = 0;
    }

    private static string? DriedId(Object item)
    {
        if (item.QualifiedItemId != DriedFlower || item.GetPreservedItemId() is not string source)
            return null;
        return DriedIds.GetValueOrDefault(Unqualify(source));
    }

    private static string Unqualify(string source) => source.StartsWith("(O)", StringComparison.Ordinal) ? source[3..] : source;

    private static void ShowDriedName(Object __instance, ref string __result)
    {
        if (DriedId(__instance) is string id && ItemRegistry.GetData(id) is { } data)
            __result = data.DisplayName;
    }

    private static bool DrawDriedIcon(Object __instance, SpriteBatch spriteBatch, Vector2 location, float scaleSize,
        float transparency, float layerDepth, StackDrawType drawStackNumber, Color __6, bool drawShadow)
    {
        if (DriedId(__instance) is not string id || ItemRegistry.GetData(id) is not { } data)
            return true;

        // The two vanilla overrides name their color argument differently.
        Color tint = __6;
        if (drawShadow)
            __instance.DrawShadow(spriteBatch, location, tint, layerDepth);
        spriteBatch.Draw(data.GetTexture(), location + new Vector2(32f), data.GetSourceRect(), tint * transparency,
            0f, new Vector2(8f), 4f * scaleSize, SpriteEffects.None, layerDepth);
        __instance.DrawMenuIcons(spriteBatch, location, scaleSize, transparency, layerDepth, drawStackNumber, tint);
        return false;
    }

    private static bool DrawHeldDriedFlower(Object __instance, SpriteBatch spriteBatch, Vector2 objectPosition, Farmer f)
    {
        if (DriedId(__instance) is not string id || ItemRegistry.GetData(id) is not { } data)
            return true;

        float depth = Math.Max(0f, (f.StandingPixel.Y + 3) / 10000f);
        spriteBatch.Draw(data.GetTexture(), objectPosition, data.GetSourceRect(), Color.White, 0f, Vector2.Zero, 4f, SpriteEffects.None, depth);
        return false;
    }

    private static void AddDryingRules(IDictionary<string, MachineData> machines)
    {
        if (!machines.TryGetValue("(BC)Dehydrator", out var machine) || machine.OutputRules is not { } rules)
            return;

        // Cornucopia's compatibility patches can remove just the dehydrator recipe. Check the loaded rules.
        foreach (var entry in Varieties)
        {
            string variety = entry.Name;
            string flower = FlowerPrefix + variety;
            string ruleId = "tsxwslk.CommerceMod_Dry" + variety;
            if (rules.Any(rule => rule.Id == ruleId || HandlesFlower(rule, flower)))
                continue;

            // The game tries rules in order. Conditional and more specific mod recipes get first choice.
            rules.Add(new MachineOutputRule
            {
                Id = ruleId,
                Triggers = new() { new() { RequiredItemId = "(O)" + flower, RequiredCount = 5 } },
                OutputItem = new() { new() { ItemId = DriedPrefix + variety, PreserveId = "DROP_IN" } },
                DaysUntilReady = 1,
                InvalidCountMessage = @"[LocalizedText Strings\Objects:Machine_NeedsInputCount 5]"
            });
        }
    }

    private static bool HandlesFlower(MachineOutputRule rule, string flower) =>
        rule.OutputItem?.Any(output => output.Condition is null && output.ItemId is "Cornucopia_DriedFlower" or DriedFlower) == true
        && rule.Triggers?.Any(trigger => trigger.Trigger.HasFlag(MachineOutputTrigger.ItemPlacedInMachine)
            && trigger.Condition is null && (trigger.RequiredItemId is null || trigger.RequiredItemId == flower || trigger.RequiredItemId == "(O)" + flower)
            && (trigger.RequiredTags is null || trigger.RequiredTags.All(tag => tag is "category_flowers" or "flower_item"))) == true;

    // Market keys group equivalent dried flowers across packs without changing the actual inventory items.
    internal static string MarketId(Object item)
    {
        string id = item.QualifiedItemId;
        if (id is not (DriedFlower or EssentialOil) || item.GetPreservedItemId() is not string source)
            return id;

        string flower = Unqualify(source);
        if (id == DriedFlower && DriedIds.TryGetValue(flower, out string? driedId))
            return driedId;
        return id + "|" + flower;
    }

    internal static string OilId(string flower) => EssentialOil + "|" + Unqualify(flower);

    internal static string DisplayName(string marketId, string savedName = "")
    {
        if (marketId.StartsWith(EssentialOil + "|", StringComparison.Ordinal)
            && ItemRegistry.GetData("(O)" + marketId[(EssentialOil.Length + 1)..]) is { } source)
            return translation.Get("garden.oil", new { flower = source.DisplayName });
        return marketId.Contains('|') || marketId is DriedFlower or EssentialOil
            ? savedName : ItemRegistry.GetData(marketId)?.DisplayName ?? savedName;
    }

    internal sealed record Process(string Machine, string ItemId, int Count, int Minutes);

    internal static IEnumerable<Process> Processes(string flower, IDictionary<string, MachineData> machines)
    {
        if (ItemRegistry.Create(flower, 5, allowNull: true) is not Object input)
            yield break;
        foreach (string id in new[] { "(BC)Dehydrator", DryingRack, Alembic })
        {
            if (!machines.TryGetValue(id, out var data) || data.OutputRules is null
                || ItemRegistry.Create(id, allowNull: true) is not Object machine
                || !MachineDataUtility.TryGetMachineOutputRule(machine, data, MachineOutputTrigger.ItemPlacedInMachine,
                    input, Game1.player, Game1.getFarm(), out var rule, out var trigger, out _, out _) || rule.OutputItem is null)
                continue;
            string dried = DriedIds[input.ItemId];
            foreach (var output in rule.OutputItem)
            {
                if (!GameStateQuery.CheckConditions(output.Condition, Game1.getFarm(), Game1.player, inputItem: input))
                    continue;
                string? product = ItemRegistry.QualifyItemId(output.ItemId);
                if (product == dried || (output.PreserveId == "DROP_IN" && product is DriedFlower or EssentialOil))
                {
                    int minutes = rule.DaysUntilReady >= 0 ? rule.DaysUntilReady * 1200 : rule.MinutesUntilReady;
                    if (id == DryingRack)
                        minutes *= 2;
                    yield return new Process(id, product == EssentialOil ? EssentialOil : dried, Math.Max(1, trigger.RequiredCount), Math.Max(1, minutes));
                }
                if (rule.UseFirstValidOutput)
                    break;
            }
        }
    }
}
