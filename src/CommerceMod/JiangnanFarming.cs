using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Machines;
using StardewValley.TerrainFeatures;

namespace CommerceMod;

internal static class JiangnanFarming
{
    private const string Culture = Jiangnan.ObjectPrefix + "Culture";

    internal static void Register(IModHelper helper, string modId, MapControlsConfig config)
    {
        var harmony = new Harmony(modId);
        harmony.Patch(AccessTools.Method(typeof(HoeDirt), nameof(HoeDirt.plant)),
            postfix: new HarmonyMethod(typeof(JiangnanFarming), nameof(SelectHarvest)));
        harmony.Patch(AccessTools.Method(typeof(HoeDirt), nameof(HoeDirt.CheckApplyFertilizerRules)),
            postfix: new HarmonyMethod(typeof(JiangnanFarming), nameof(CheckCulture)));
        GameStateQuery.Register("tsxwslk.CommerceMod_CompactMillStarch", (_, _) => config.EnableCompactMillStarch && CommerceBoard.JiangnanUnlocked());
        helper.Events.Content.AssetRequested += (_, e) =>
        {
            if (!e.NameWithoutLocale.IsEquivalentTo("Data/Machines"))
                return;
            e.Edit(asset =>
            {
                var machines = asset.AsDictionary<string, MachineData>().Data;
                if (machines.TryGetValue("(BC)16", out var press) && press.OutputRules is { } pressing)
                    pressing.Add(new MachineOutputRule
                    {
                        Id = Jiangnan.Prefix + "PressTofu",
                        Triggers = new() { new() { RequiredItemId = Jiangnan.ObjectPrefix + "Soybean",
                            RequiredCount = 1, Condition = "tsxwslk.CommerceMod_JiangnanUnlocked" } },
                        OutputItem = new() { new() { ItemId = Jiangnan.ObjectPrefix + "Tofu" } },
                        MinutesUntilReady = 120
                    });
                if (machines.TryGetValue("(BC)Dehydrator", out var dryer) && dryer.OutputRules is { } rules)
                    rules.Insert(0, new MachineOutputRule
                    {
                        Id = Jiangnan.Prefix + "DryOsmanthus",
                        Triggers = new() { new() { RequiredItemId = Jiangnan.ObjectPrefix + "Osmanthus", RequiredCount = 5 } },
                        OutputItem = new() { new() { ItemId = Jiangnan.ObjectPrefix + "DriedOsmanthus" } },
                        DaysUntilReady = 1,
                        InvalidCountMessage = @"[LocalizedText Strings\Objects:Machine_NeedsInputCount 5]"
                    });
                if (machines.TryGetValue("(BC)Cornucopia_CompactMill", out var mill) && mill.OutputRules is { } grinding)
                    grinding.Add(new MachineOutputRule
                    {
                        Id = Jiangnan.Prefix + "GrindStarch",
                        Triggers = new() { new() { RequiredItemId = Jiangnan.ObjectPrefix + "WaterChestnut",
                            RequiredCount = 1, Condition = "tsxwslk.CommerceMod_CompactMillStarch" } },
                        OutputItem = new() { new() { ItemId = Jiangnan.ObjectPrefix + "Starch" } },
                        MinutesUntilReady = 120
                    });
            }, AssetEditPriority.Late + 2);
        };
    }

    private static void CheckCulture(HoeDirt __instance, string fertilizerId, ref HoeDirtFertilizerApplyStatus __result)
    {
        if (__result == HoeDirtFertilizerApplyStatus.Okay && __instance.crop != null
            && fertilizerId is Culture or Jiangnan.Prefix + "Culture")
            __result = HoeDirtFertilizerApplyStatus.CropAlreadySprouted;
    }

    // The crop already persists its harvest item and sprite row. Don't change the shared seed data.
    private static void SelectHarvest(HoeDirt __instance, bool isFertilizer, bool __result)
    {
        if (!__result || isFertilizer || __instance.crop is not Crop crop
            || crop.netSeedIndex.Value != Jiangnan.Prefix + "WildRiceSeeds" || __instance.fertilizer.Value != Culture)
            return;
        crop.indexOfHarvest.Value = Jiangnan.Prefix + "RiceStem";
        crop.rowInSpriteSheet.Value = 6;
        crop.updateDrawMath(__instance.Tile);
    }
}
