using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;

namespace CommerceMod;

internal static class GusOrder
{
    private const string MailId = "tsxwslk.CommerceMod_GusStarterOrder";
    private const string StarterOrderKey = "tsxwslk.CommerceMod/GusStarterOrder";
    private const string WeeklyOrderKey = "tsxwslk.CommerceMod/GusWeeklyOrder";
    private const string JournalId = "tsxwslk.CommerceMod_GusOrder";
    private const string Egg = "(O)176";
    private const string Milk = "(O)184";
    private const int DaysPerWeek = 7;
    private const int StarterQuantity = 5;
    private static ITranslationHelper translation = null!;
    private static MarketLedger ledger = null!;

    internal sealed record Offer(string ItemId, int Reward, int Quantity = StarterQuantity, int? WeekStartDay = null)
    {
        internal int DueDay => WeekStartDay is int start ? start + DaysPerWeek - 1 : Game1.Date.TotalDays + DaysPerWeek;
    }

    internal sealed record Order(string ItemId, int Reward, int DueDay, bool Delivered,
        int Quantity = StarterQuantity, int? DeliveredDay = null, int? WeekStartDay = null)
    {
        internal bool IsExpired => !Delivered && Game1.Date.TotalDays > DueDay;

    }

    internal sealed record WeeklyOrders(Order? Current = null, Order? LastReceipt = null);

    internal static void Register(IModHelper helper, string modId, MarketLedger marketLedger)
    {
        translation = helper.Translation;
        ledger = marketLedger;
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (!MarketStock.IsCommerceFarmHost())
                return;

            if (Game1.player.experiencePoints[Farmer.farmingSkill] > 0)
                SendInvitation(tomorrow: false);

            // Older receipts did not record a delivery date. Start their weekly cycle from this load.
            if (GetStarterOrder() is { Delivered: true, DeliveredDay: null } && !Game1.getFarm().modData.ContainsKey(StarterOrderKey + "/CycleStart"))
                Game1.getFarm().modData[StarterOrderKey + "/CycleStart"] = Game1.Date.TotalDays.ToString();
            SyncJournal();
        };
        helper.Events.GameLoop.DayStarted += (_, _) => SyncJournal();
        var harmony = new Harmony(modId);
        harmony.Patch(AccessTools.Method(typeof(Crop), nameof(Crop.harvest)),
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

    internal static Order? GetStarterOrder() => Read<Order>(StarterOrderKey);

    internal static WeeklyOrders GetWeeklyOrders() => Read<WeeklyOrders>(WeeklyOrderKey) ?? new WeeklyOrders();

    private static T? Read<T>(string key) where T : class
    {
        if (!MarketStock.IsCommerceFarmHost() || !Game1.getFarm().modData.TryGetValue(key, out string? data))
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(data);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static Offer? GetOffer()
    {
        Order? starter = GetStarterOrder();
        if (starter is not { Delivered: true })
        {
            if (starter is { IsExpired: false } || !HasInvitation())
                return null;

            return Game1.season switch
            {
                Season.Summer => new Offer("(O)256", 330),
                Season.Fall => new Offer("(O)272", 335),
                _ => new Offer("(O)24", 190)
            };
        }

        int week = GetWeekStart(Game1.Date.TotalDays);
        int firstWeek = GetFirstWeeklyDay(starter);
        WeeklyOrders weekly = GetWeeklyOrders();
        if (week < firstWeek || weekly.Current?.WeekStartDay >= week)
            return null;

        int rotation = (week - firstWeek) / DaysPerWeek % 3;
        if (rotation == 1 && HasAnimalProducing(Egg))
            return new Offer(Egg, 330, Quantity: 6, WeekStartDay: week);
        if (rotation == 2 && HasAnimalProducing(Milk))
            return new Offer(Milk, 560, Quantity: 4, WeekStartDay: week);

        (string itemId, int unitPrice) = Game1.season switch
        {
            Season.Summer => ("(O)256", 66),
            Season.Fall => ("(O)272", 67),
            Season.Winter => ("(O)Powdermelon", 66),
            _ => ("(O)24", 40)
        };
        const int quantity = 8;
        return new Offer(itemId, unitPrice * quantity, quantity, week);
    }

    internal static int GetNextWeeklyDay(Order starter) =>
        Math.Max(GetFirstWeeklyDay(starter), GetNextWeekStart(Game1.Date.TotalDays));

    internal static int GetNextWeekStart(int day) => GetWeekStart(day) + DaysPerWeek;

    private static int GetFirstWeeklyDay(Order starter)
    {
        if (starter.DeliveredDay is int delivered)
            return GetNextWeekStart(delivered);
        string? cycle = Game1.getFarm().modData.GetValueOrDefault(StarterOrderKey + "/CycleStart");
        return GetNextWeekStart(int.TryParse(cycle, out int day) ? day : Game1.Date.TotalDays);
    }

    private static int GetWeekStart(int day) => day - day % DaysPerWeek;

    private static bool HasAnimalProducing(string itemId)
    {
        Farm farm = Game1.getFarm();
        IEnumerable<FarmAnimal> animals = farm.Animals.Values.Concat(farm.buildings
            .Select(building => building.GetIndoors()).OfType<AnimalHouse>().SelectMany(house => house.Animals.Values));
        return animals.Any(animal => animal.GetAnimalData()?.ProduceItemIds?.Any(produce =>
            MatchesItemId(itemId, ItemRegistry.QualifyItemId(produce.ItemId))) == true);
    }

    private static bool MatchesItemId(string expected, string? actual) => expected == actual || expected switch
    {
        Egg => actual is "(O)174" or "(O)180" or "(O)182",
        Milk => actual == "(O)186",
        _ => false
    };

    internal static string GetItemName(string itemId) => itemId == Egg
        ? translation.Get("gus-order.chicken-eggs").ToString()
        : ItemRegistry.GetDataOrErrorItem(itemId).DisplayName;

    internal static DeliveryGoods Goods(string id, int quantity) => new(id, quantity, GetItemName(id),
        item => MatchesItemId(id, item.QualifiedItemId));

    internal static bool TryAccept(Offer offer)
    {
        if (!MarketStock.IsCommerceFarmHost() || offer != GetOffer())
            return false;

        var order = new Order(offer.ItemId, offer.Reward, offer.DueDay, Delivered: false, offer.Quantity, WeekStartDay: offer.WeekStartDay);
        var data = Game1.getFarm().modData;
        if (offer.WeekStartDay is null)
            data[StarterOrderKey] = JsonSerializer.Serialize(order);
        else
            data[WeeklyOrderKey] = JsonSerializer.Serialize(GetWeeklyOrders() with { Current = order });
        SyncJournal();
        return true;
    }

    internal static void SyncJournal()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        if (GetActiveOrder() is not Order order)
        {
            CommerceJournal.Remove(JournalId);
            return;
        }
        var due = new WorldDate { TotalDays = order.DueDay };
        string objective = translation.Get("gus-order.journal", new
        {
            item = GetItemName(order.ItemId), order.Quantity, order.Reward,
            date = Utility.getDateStringFor(due.DayOfMonth, due.SeasonIndex, due.Year)
        });
        string title = GetOrderTitle(order);
        CommerceJournal.Track(JournalId, title, objective, Goods(order.ItemId, order.Quantity).Progress);
    }

    internal static Order? GetActiveOrder()
    {
        Order? starter = GetStarterOrder();
        Order? order = starter is { Delivered: true } ? GetWeeklyOrders().Current : starter;
        return order is { IsExpired: false, Delivered: false } ? order : null;
    }

    private static string GetOrderTitle(Order order) =>
        translation.Get(order.WeekStartDay is null ? "gus-order.journal-title" : "gus-order.weekly-title");

    internal static bool TryCompleteDelivery(Order order, DeliveryPlan plan)
    {
        if (!MarketStock.IsCommerceFarmHost() || GetActiveOrder() != order || !plan.Take(new[] { Goods(order.ItemId, order.Quantity) }))
            return false;

        Farm farm = Game1.getFarm();
        Order receipt = order with { Delivered = true, DeliveredDay = Game1.Date.TotalDays };
        if (order.WeekStartDay is null)
            farm.modData[StarterOrderKey] = JsonSerializer.Serialize(receipt);
        else
            farm.modData[WeeklyOrderKey] = JsonSerializer.Serialize(new WeeklyOrders(receipt, receipt));

        Game1.player.Money = (int)Math.Min(int.MaxValue, (long)Game1.player.Money + order.Reward);
        CommerceJournal.Complete(JournalId);
        ledger.RecordOrderDelivery(farm, new MarketLedger.OrderDelivery(order.ItemId, order.Quantity, order.Reward));
        return true;
    }
}
