using System.Text.Json;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;

namespace CommerceMod;

internal static class GusOrder
{
    private const string MailId = "tsxwslk.CommerceMod_GusStarterOrder";
    private const string OrderKey = "tsxwslk.CommerceMod/GusStarterOrder";
    private const int DeliveryDays = 7;
    internal const int Quantity = 5;

    internal sealed record Offer(string ItemId, int Reward);
    internal sealed record Order(string ItemId, int Reward, int DueDay, bool Delivered)
    {
        internal bool IsExpired => !Delivered && Game1.Date.TotalDays > DueDay;
    }

    internal enum DeliveryResult { Unavailable, VisitGus, MissingItems, Delivered }

    internal static void Register(IModHelper helper, string modId)
    {
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (MarketStock.IsCommerceFarmHost() && Game1.player.experiencePoints[Farmer.farmingSkill] > 0)
                SendInvitation(tomorrow: false);
        };

        new Harmony(modId).Patch(AccessTools.Method(typeof(Crop), nameof(Crop.harvest)),
            prefix: new HarmonyMethod(typeof(GusOrder), nameof(BeforeHarvest)),
            postfix: new HarmonyMethod(typeof(GusOrder), nameof(AfterHarvest)));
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

    internal static DeliveryResult Deliver()
    {
        if (GetOrder() is not { IsExpired: false, Delivered: false } order)
            return DeliveryResult.Unavailable;

        if (!CanDeliverHere())
            return DeliveryResult.VisitGus;

        Farmer player = Game1.player;
        if (player.Items.CountId(order.ItemId) < Quantity)
            return DeliveryResult.MissingItems;

        string receipt = JsonSerializer.Serialize(order with { Delivered = true });
        player.Items.ReduceId(order.ItemId, Quantity);
        player.Money += order.Reward;
        Game1.getFarm().modData[OrderKey] = receipt;
        return DeliveryResult.Delivered;
    }

    private static bool CanDeliverHere()
    {
        if (Game1.currentLocation is not { Name: "Saloon" } saloon
            || saloon.getCharacterFromName("Gus") is not { IsInvisible: false } gus || gus.isSleeping.Value)
            return false;

        var distance = Game1.player.TilePoint - gus.TilePoint;
        return System.Math.Abs(distance.X) + System.Math.Abs(distance.Y) <= 3;
    }
}
