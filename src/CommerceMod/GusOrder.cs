using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using StardewValley.SpecialOrders;
using xTile.Dimensions;

namespace CommerceMod;

internal static class GusOrder
{
    private const string MailId = "tsxwslk.CommerceMod_GusStarterOrder";
    private const string StarterOrderKey = "tsxwslk.CommerceMod/GusStarterOrder";
    private const string WeeklyOrderKey = "tsxwslk.CommerceMod/GusWeeklyOrder";
    private const string FridgeId = "GusFridge";
    private const string JournalId = "tsxwslk.CommerceMod_GusOrder";
    private const string Egg = "(O)176";
    private const string Milk = "(O)184";
    private const int DaysPerWeek = 7;
    private const int StarterQuantity = 5;
    private static bool openingVanillaFridge;
    private static ITranslationHelper translation = null!;
    private static MarketLedger ledger = null!;
    private static CommerceBoard board = null!;
    private static xTile.Map? fridgeMap;
    private static Point? fridgeTile;

    internal sealed record Offer(string ItemId, int Reward, int Quantity = StarterQuantity, int? WeekStartDay = null)
    {
        internal int DueDay => WeekStartDay is int start ? start + DaysPerWeek - 1 : Game1.Date.TotalDays + DaysPerWeek;
    }

    internal sealed record Order(string ItemId, int Reward, int DueDay, bool Delivered,
        int Quantity = StarterQuantity, int? DeliveredDay = null, int? WeekStartDay = null)
    {
        internal bool IsExpired => !Delivered && Game1.Date.TotalDays > DueDay;

        internal bool Accepts(Item? item) => item is not null && MatchesItemId(ItemId, item.QualifiedItemId);
    }

    internal sealed record WeeklyOrders(Order? Current = null, Order? LastReceipt = null);

    internal static void Register(IModHelper helper, string modId, MarketLedger marketLedger, CommerceBoard commerceBoard)
    {
        translation = helper.Translation;
        ledger = marketLedger;
        board = commerceBoard;
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (!MarketStock.IsCommerceFarmHost())
                return;

            if (Game1.player.experiencePoints[Farmer.farmingSkill] > 0)
                SendInvitation(tomorrow: false);

            // Older receipts did not record a delivery date. Start their weekly cycle from this load.
            if (GetStarterOrder() is { Delivered: true, DeliveredDay: null } starter)
                Game1.getFarm().modData[StarterOrderKey] = JsonSerializer.Serialize(starter with { DeliveredDay = Game1.Date.TotalDays });
            SyncJournal();
        };
        helper.Events.GameLoop.DayStarted += (_, _) => SyncJournal();
        helper.Events.Player.Warped += (_, e) =>
        {
            if (e.IsLocalPlayer)
                fridgeMap = null;
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => fridgeMap = null;
        helper.Events.Display.RenderedWorld += (_, e) => DrawFridgeMarker(e.SpriteBatch);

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

    private static int GetFirstWeeklyDay(Order starter) => GetNextWeekStart(starter.DeliveredDay ?? Game1.Date.TotalDays);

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

    internal static bool TryAccept(Offer offer)
    {
        if (offer != GetOffer())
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

    private static void SyncJournal()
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
        CommerceJournal.Track(JournalId, title, objective, objective);
    }

    internal static Order? GetActiveOrder()
    {
        Order? starter = GetStarterOrder();
        Order? order = starter is { Delivered: true } ? GetWeeklyOrders().Current : starter;
        return order is { IsExpired: false, Delivered: false } ? order : null;
    }

    private static string GetOrderTitle(Order order) =>
        translation.Get(order.WeekStartDay is null ? "gus-order.journal-title" : "gus-order.weekly-title");

    private static SpecialOrder? GetVanillaFridgeOrder(Farmer player) =>
        player.team.specialOrders.FirstOrDefault(order => order.UsesDropBox(FridgeId));

    private static bool IsFridgeDropBox(string[]? action) =>
        action is { Length: >= 2 } && action[0] == "DropBox" && action[1] == FridgeId;

    private static bool IsFridgeAction(GameLocation location, string[]? action, Farmer player) =>
        location.Name == "Saloon" && player == Game1.player && IsFridgeDropBox(action);

    private static bool HasFridgeDelivery() =>
        GetActiveOrder() is not null || board.HasTastingDelivery || GetVanillaFridgeOrder(Game1.player) is not null;

    private static Point? FindFridgeTile(GameLocation saloon)
    {
        if (saloon.Map?.GetLayer("Buildings") is not { } layer)
            return null;

        for (int y = 0; y < layer.LayerHeight; y++)
        {
            for (int x = 0; x < layer.LayerWidth; x++)
            {
                if (layer.Tiles[x, y] is not null && IsFridgeDropBox(saloon.GetTilePropertySplitBySpaces("Action", "Buildings", x, y)))
                    return new Point(x, y);
            }
        }
        return null;
    }

    private static void DrawFridgeMarker(SpriteBatch batch)
    {
        if (Game1.eventUp || !MarketStock.IsCommerceFarmHost() || Game1.currentLocation is not { Name: "Saloon" } saloon
            || saloon.Map is not { } map || !HasFridgeDelivery())
            return;

        if (fridgeMap != map)
        {
            fridgeMap = map;
            fridgeTile = FindFridgeTile(saloon);
        }
        if (fridgeTile is not Point tile)
            return;

        const string marker = "?";
        const float scale = 1.25f;
        Vector2 position = tile.ToVector2() * Game1.tileSize + new Vector2(Game1.tileSize / 2f, -12f);
        position.Y += 4f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250.0);
        if (!Utility.isOnScreen(position, Game1.tileSize))
            return;

        Vector2 origin = Game1.dialogueFont.MeasureString(marker) * scale / 2f;
        Utility.drawTextWithShadow(batch, marker, Game1.dialogueFont, Game1.GlobalToLocal(Game1.viewport, position) - origin,
            Color.Gold, scale, layerDepth: 1f);
    }

    private static void EnableFridgeAction(GameLocation __instance, string[] action, Farmer who, ref bool __result)
    {
        if (__result && !openingVanillaFridge && IsFridgeAction(__instance, action, who)
            && (GetActiveOrder() is not null || board.HasTastingDelivery))
            __result = false;
    }

    private static bool BeforeFridgeAction(GameLocation __instance, string[] action, Farmer who, Location tileLocation, ref bool __result)
    {
        if (openingVanillaFridge || !IsFridgeAction(__instance, action, who))
            return true;

        Order? order = GetActiveOrder();
        var choices = board.GetTastingDeliveryChoices().ToList();
        if (order is not null)
            choices.Insert(0, new Response("Commerce", GetOrderTitle(order)));
        if (choices.Count == 0)
            return true;

        SpecialOrder? vanillaOrder = GetVanillaFridgeOrder(who);
        if (vanillaOrder is null && choices.Count == 1)
            OpenDelivery(choices[0].responseKey);
        else
        {
            if (vanillaOrder is not null)
                choices.Add(new Response("Vanilla", vanillaOrder.GetName()));
            choices.Add(new Response("Cancel", translation.Get("gus-order.fridge-cancel")));
            __instance.createQuestionDialogue(translation.Get("gus-order.fridge-choice"), choices.ToArray(), (_, response) => OpenDelivery(response));
        }

        __result = true;
        return false;

        void OpenDelivery(string response)
        {
            if (response == "Commerce" && order is not null && GetActiveOrder() == order)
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
            else if (response is not ("Cancel" or "Commerce"))
                board.OpenTastingDelivery(response);
        }
    }

    internal static bool TryCompleteDelivery(Order order)
    {
        if (GetActiveOrder() != order || Game1.currentLocation?.Name != "Saloon")
            return false;

        Farm farm = Game1.getFarm();
        Order receipt = order with { Delivered = true, DeliveredDay = Game1.Date.TotalDays };
        if (order.WeekStartDay is null)
            farm.modData[StarterOrderKey] = JsonSerializer.Serialize(receipt);
        else
            farm.modData[WeeklyOrderKey] = JsonSerializer.Serialize(new WeeklyOrders(receipt, receipt));

        Game1.player.Money += order.Reward;
        CommerceJournal.Complete(JournalId);
        ledger.RecordOrderDelivery(farm, new MarketLedger.OrderDelivery(order.ItemId, order.Quantity, order.Reward));
        return true;
    }
}
