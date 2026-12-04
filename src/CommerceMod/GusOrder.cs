using System.Linq;
using System.Text.Json;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using xTile.Dimensions;

namespace CommerceMod;

internal static class GusOrder
{
    private const string MailId = "tsxwslk.CommerceMod_GusStarterOrder";
    private const string OrderKey = "tsxwslk.CommerceMod/GusStarterOrder";
    private const string FridgeId = "GusFridge";
    private const int DeliveryDays = 7;
    private static bool openingVanillaFridge;
    private static ITranslationHelper translation = null!;
    internal const int Quantity = 5;

    internal sealed record Offer(string ItemId, int Reward);
    internal sealed record Order(string ItemId, int Reward, int DueDay, bool Delivered)
    {
        internal bool IsExpired => !Delivered && Game1.Date.TotalDays > DueDay;
    }

    internal static void Register(IModHelper helper, string modId)
    {
        translation = helper.Translation;
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (MarketStock.IsCommerceFarmHost() && Game1.player.experiencePoints[Farmer.farmingSkill] > 0)
                SendInvitation(tomorrow: false);
        };

        var harmony = new Harmony(modId);
        harmony.Patch(AccessTools.Method(typeof(Crop), nameof(Crop.harvest)),
            prefix: new HarmonyMethod(typeof(GusOrder), nameof(BeforeHarvest)),
            postfix: new HarmonyMethod(typeof(GusOrder), nameof(AfterHarvest)));

        helper.Events.Display.MenuChanged += (_, e) => (e.OldMenu as GusDeliveryMenu)?.ReturnItems();
        harmony.Patch(AccessTools.Method(typeof(GameLocation), nameof(GameLocation.ShouldIgnoreAction)),
            postfix: new HarmonyMethod(typeof(GusOrder), nameof(EnableFridgeAction)));
        harmony.Patch(AccessTools.Method(typeof(GameLocation), nameof(GameLocation.performAction), new[] { typeof(string[]), typeof(Farmer), typeof(Location) }),
            prefix: new HarmonyMethod(typeof(GusOrder), nameof(BeforeFridgeAction)));
    }

    private static void BeforeHarvest(Crop __instance, out int __state) => __state = __instance.dayOfCurrentPhase.Value;

    private static void AfterHarvest(Crop __instance, JunimoHarvester? junimoHarvester, bool __result, int __state)
    {
        // Regrowing crops reset their growth timer on a successful harvest and stay planted.
        if (junimoHarvester is null && !__instance.forageCrop.Value && !string.IsNullOrWhiteSpace(__instance.indexOfHarvest.Value)
            && (__result || (__instance.RegrowsAfterHarvest() && __instance.dayOfCurrentPhase.Value > __state)))
            SendInvitation(tomorrow: true);
    }

    private static void SendInvitation(bool tomorrow)
    {
        if (!MarketStock.IsCommerceFarmHost() || Game1.player.hasOrWillReceiveMail(MailId)
            || !DataLoader.Mail(Game1.content).ContainsKey(MailId))
            return;

        if (tomorrow)
            Game1.addMailForTomorrow(MailId);
        else
            Game1.player.mailbox.Add(MailId);
    }

    internal static bool HasInvitation() => MarketStock.IsCommerceFarmHost() && Game1.player.mailReceived.Contains(MailId);

    internal static Order? GetOrder()
    {
        if (!MarketStock.IsCommerceFarmHost() || !Game1.getFarm().modData.TryGetValue(OrderKey, out string? data))
            return null;

        try
        {
            return JsonSerializer.Deserialize<Order>(data);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static Offer GetOffer() => Game1.season switch
    {
        Season.Summer => new Offer("(O)256", 330),
        Season.Fall => new Offer("(O)272", 335),
        _ => new Offer("(O)24", 190)
    };

    internal static bool TryAccept(Offer offer)
    {
        if (!HasInvitation() || GetOrder() is { IsExpired: false } || offer != GetOffer())
            return false;

        Game1.getFarm().modData[OrderKey] = JsonSerializer.Serialize(
            new Order(offer.ItemId, offer.Reward, Game1.Date.TotalDays + DeliveryDays, Delivered: false));
        return true;
    }

    private static Order? GetActiveOrder() => GetOrder() is { IsExpired: false, Delivered: false } order ? order : null;

    private static bool IsFridgeAction(GameLocation location, string[]? action, Farmer player) =>
        location.Name == "Saloon" && action is { Length: >= 2 }
        && action[0] == "DropBox" && action[1] == FridgeId && player == Game1.player;

    private static void EnableFridgeAction(GameLocation __instance, string[] action, Farmer who, ref bool __result)
    {
        if (__result && !openingVanillaFridge && IsFridgeAction(__instance, action, who) && GetActiveOrder() is not null)
            __result = false;
    }

    private static bool BeforeFridgeAction(GameLocation __instance, string[] action, Farmer who, Location tileLocation, ref bool __result)
    {
        if (openingVanillaFridge || !IsFridgeAction(__instance, action, who) || GetActiveOrder() is not Order order)
            return true;

        var vanillaOrder = who.team.specialOrders.FirstOrDefault(specialOrder => specialOrder.UsesDropBox(FridgeId));
        if (vanillaOrder is null)
        {
            Game1.activeClickableMenu = new GusDeliveryMenu(order, translation);
        }
        else
        {
            __instance.createQuestionDialogue(translation.Get("gus-order.fridge-choice"), new[]
            {
                new Response("Commerce", translation.Get("services.merchant-orders")),
                new Response("Vanilla", vanillaOrder.GetName()),
                new Response("Cancel", translation.Get("gus-order.fridge-cancel"))
            }, (_, response) =>
            {
                if (response == "Commerce" && GetActiveOrder() == order)
                    Game1.activeClickableMenu = new GusDeliveryMenu(order, translation);
                else if (response == "Vanilla")
                {
                    // Re-enter the game's action so the special order uses its own items and mutex.
                    openingVanillaFridge = true;
                    try
                    {
                        __instance.performAction(action, who, tileLocation);
                    }
                    finally
                    {
                        openingVanillaFridge = false;
                    }
                }
            });
        }

        __result = true;
        return false;
    }

    internal static bool TryCompleteDelivery(Order order)
    {
        if (GetActiveOrder() != order || Game1.currentLocation?.Name != "Saloon")
            return false;

        Game1.getFarm().modData[OrderKey] = JsonSerializer.Serialize(order with { Delivered = true });
        Game1.player.Money += order.Reward;
        return true;
    }
}
