using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class BouquetWorkbench
{
    private const string Tulip = "(O)591";
    private const string BlueJazz = "(O)597";
    private static ITranslationHelper translation = null!;

    internal static void Register(string modId, ITranslationHelper translations)
    {
        translation = translations;
        new Harmony(modId).Patch(AccessTools.Method(typeof(Object), nameof(Object.PlaceInMachine)),
            prefix: new HarmonyMethod(typeof(BouquetWorkbench), nameof(CheckSecondFlower)),
            postfix: new HarmonyMethod(typeof(BouquetWorkbench), nameof(ConsumeSecondFlower)));
    }

    private static bool CheckSecondFlower(Object __instance, Item? inputItem, bool probe, Farmer who, bool showMessages,
        ref bool __result, out string? __state)
    {
        __state = null;
        if (__instance.QualifiedItemId != "(BC)" + CommerceBoard.WorkbenchId || __instance.heldObject.Value is not null)
            return true;

        string? other = inputItem?.QualifiedItemId switch { Tulip => BlueJazz, BlueJazz => Tulip, _ => null };
        if (other is null)
            return true;
        if ((Object.autoLoadFrom ?? who.Items).CountId(other) > 0)
        {
            __state = other;
            return true;
        }
        if (!probe && showMessages && Object.autoLoadFrom is null)
        {
            string flower = ItemRegistry.GetDataOrErrorItem(other).DisplayName;
            Game1.showRedMessage(translation.Get("commission.bouquet.missing-flower", new { flower }));
            who.ignoreItemConsumptionThisFrame = true;
        }
        __result = false;
        return false;
    }

    private static void ConsumeSecondFlower(Farmer who, bool probe, bool __result, string? __state)
    {
        if (!probe && __result && __state is not null)
            (Object.autoLoadFrom ?? who.Items).ReduceId(__state, 1);
    }
}
