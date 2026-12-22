using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Menus;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class MarketLedger
{
    private const string LedgerKey = "tsxwslk.CommerceMod/MarketLedger";
    private const string LegacySaleKey = "tsxwslk.CommerceMod/LastMarketSale";
    private const string DiningCoversKey = "tsxwslk.CommerceMod/DiningCovers";
    internal const int StableDiningCovers = 10;
    private readonly ITranslationHelper translation;

    internal sealed record Sale(int Year, int Season, int Day, string Buyer, string ItemId, string ItemName, int Quality, long Price,
        int Quantity = 1, Guid? BuildingId = null);
    internal enum ShoppingResult { Stock = 0, Substitute = 2 }
    internal sealed record ShoppingNote(string Buyer, string ItemId, string ItemName, ShoppingResult Result);
    internal sealed record WantedItem(string ItemId, string ItemName, int Quantity, bool FollowUp = false, int? Fulfilled = null);
    internal sealed record ShoppingList(string Buyer, WantedItem[] Items, bool Finished = false);
    internal sealed record OrderDelivery(string ItemId, int Quantity, int Reward, string? CommissionKey = null,
        string? ContractBuyer = null, string? ContractItemName = null);
    internal sealed record ConstructionExpense(string BuildingName, int Amount);
    internal sealed record StockItem(string ItemId, string ItemName, int Quality, int Quantity);
    internal sealed record Day(int TotalDays, List<string> Visitors, List<Sale> Sales, int? LastArrivalMinute = null)
    {
        public List<OrderDelivery> OrderDeliveries { get; init; } = new();
        public List<ShoppingNote> ShoppingNotes { get; init; } = new();
        public List<ShoppingList> ShoppingLists { get; init; } = new();
        public List<ConstructionExpense> ConstructionExpenses { get; init; } = new();
        public long? ShippingRevenue { get; init; }
        public Dictionary<Guid, StockItem[]>? ClosingStock { get; init; }
    }
    private sealed record Ledger(List<Day> Days, Sale? LastSale)
    {
        public Dictionary<string, int> LastRetailVisits { get; init; } = new();
        public Dictionary<string, List<WantedItem>> PendingRetailWishes { get; init; } = new();
    }
    internal sealed record DailyView(string Summary, string[] Transactions, string[] Demand);
    internal sealed record BranchView(string Summary, string[] Transactions, string[]? Stock);
    internal sealed record Settlement(string Summary, string[] Expenses);

    internal MarketLedger(ITranslationHelper translation) => this.translation = translation;

    internal static void Register(IModHelper helper, string modId)
    {
        helper.Events.GameLoop.DayEnding += (_, _) => CaptureClosingStock();
        var harmony = new Harmony(modId);
        harmony.Patch(AccessTools.Method(typeof(Game1), nameof(Game1.showEndOfNightStuff)),
            prefix: new HarmonyMethod(typeof(MarketLedger), nameof(CaptureShippingRevenue)));
        harmony.Patch(AccessTools.Method(typeof(CarpenterMenu), nameof(CarpenterMenu.ConsumeResources)),
            postfix: new HarmonyMethod(typeof(MarketLedger), nameof(RecordConstructionExpense)));
    }

    internal static IEnumerable<Building> GetBranches(Farm farm) => FarmShop.GetBuildings(farm).Concat(FarmRestaurant.GetBuildings(farm));

    private static void CaptureClosingStock()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;

        Farm farm = Game1.getFarm();
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        var stock = new Dictionary<Guid, StockItem[]>();
        foreach (Building building in GetBranches(farm))
        {
            if (GetStock(building) is StockItem[] items)
                stock[building.id.Value] = items;
        }
        Write(farm, ledger, day with { ClosingStock = stock, ShippingRevenue = day.ShippingRevenue ?? 0 });
    }

    private static void CaptureShippingRevenue()
    {
        // Vanilla has settled the bin and collected mini-bin shipments before showing this summary.
        if (!MarketStock.IsCommerceFarmHost() || Game1.Date.TotalDays == 0 || Game1.player.displayedShippedItems.Count == 0)
            return;

        Farm farm = Game1.getFarm();
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays - 1);
        long revenue = Game1.player.displayedShippedItems.OfType<Object>()
            .Sum(item => (long)item.sellToStorePrice(-1L) * item.Stack);
        Write(farm, ledger, day with { ShippingRevenue = revenue });
    }

    private static void RecordConstructionExpense(CarpenterMenu __instance)
    {
        if (!MarketStock.IsCommerceFarmHost() || __instance.TargetLocation != Game1.getFarm()
            || __instance.Blueprint is not CarpenterMenu.BlueprintEntry { BuildCost: > 0 } blueprint
            || (blueprint.Id != CompanionDrone.HangarId && !FarmShop.IsShopBlueprint(blueprint.Id) && !FarmRestaurant.IsDiningBlueprint(blueprint.Id)))
            return;

        Farm farm = Game1.getFarm();
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        day.ConstructionExpenses.Add(new ConstructionExpense(blueprint.DisplayName, blueprint.BuildCost));
        Write(farm, ledger, day);
    }

    internal Day GetToday(Farm farm) => GetDay(Read(farm), Game1.Date.TotalDays);

    internal void RecordArrival(Farm farm, string buyer, int minute, MarketShopping shopping)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        day.Visitors.Add(buyer);
        ledger.LastRetailVisits[buyer] = day.TotalDays;
        day.ShoppingLists.Add(new ShoppingList(buyer, shopping.Wishes
            .Select(wish => new WantedItem(wish.ItemId, GardenProcessing.DisplayName(wish.ItemId), wish.Quantity, wish.FollowUp)).ToArray()));
        Write(farm, ledger, day with { LastArrivalMinute = minute });
    }

    internal IReadOnlyList<MarketShopping.Wish> GetFollowUps(Farm farm, string buyer)
    {
        Ledger ledger = Read(farm);
        return GetFollowUps(ledger, buyer, Game1.Date.TotalDays);
    }

    internal IEnumerable<NPC> GetRetailRotation(Farm farm) => GetRetailRotation(Read(farm));

    private static IEnumerable<NPC> GetRetailRotation(Ledger ledger)
    {
        int today = Game1.Date.TotalDays;
        // Rotate ties by date so alphabetical order doesn't decide who gets the morning slots.
        NPC[] residents = RetailVillagers.Residents().ToArray();
        int offset = today % Math.Max(1, residents.Length);
        return residents.Skip(offset).Concat(residents.Take(offset))
            .OrderBy(npc => ledger.LastRetailVisits.GetValueOrDefault(npc.Name, -1));
    }

    private static IReadOnlyList<MarketShopping.Wish> GetFollowUps(Ledger ledger, string buyer, int today)
    {
        if (ledger.PendingRetailWishes.TryGetValue(buyer, out List<WantedItem>? pending))
            return pending.Select(wanted => MarketShopping.FollowUpCategory(wanted.ItemId) is int category
                ? new MarketShopping.Wish(wanted.ItemId, category, wanted.Quantity, FollowUp: true) : null)
                .OfType<MarketShopping.Wish>().ToArray();

        Day yesterday = GetDay(ledger, today - 1);
        ShoppingList? list = yesterday.ShoppingLists.FirstOrDefault(entry => entry.Buyer == buyer && entry.Finished);
        if (list is null)
            return Array.Empty<MarketShopping.Wish>();

        var wishes = new List<MarketShopping.Wish>();
        foreach (WantedItem wanted in list.Items)
        {
            int remaining = wanted.Quantity - (wanted.Fulfilled ?? CountBought(yesterday.Sales, buyer, wanted.ItemId));
            string id = MarketShopping.NormalizeItemId(wanted.ItemId);
            if (wanted.FollowUp || remaining <= 0 || MarketShopping.FollowUpCategory(id) is not int category)
                continue;
            if (wishes.All(wish => wish.Category != category))
                wishes.Add(new MarketShopping.Wish(id, category, remaining, FollowUp: true));
        }
        return wishes;
    }

    internal void RecordDeparture(Farm farm, string buyer, MarketShopping shopping)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        int index = day.ShoppingLists.FindIndex(list => list.Buyer == buyer && !list.Finished);
        if (index < 0)
            return;
        ledger.PendingRetailWishes[buyer] = shopping.Wishes.Where(wish => !wish.FollowUp && shopping.GetRemaining(wish) > 0)
            .Select(wish => new WantedItem(wish.ItemId, GardenProcessing.DisplayName(wish.ItemId),
                shopping.GetRemaining(wish), true)).ToList();
        day.ShoppingLists[index] = day.ShoppingLists[index] with
        {
            Finished = true,
            Items = day.ShoppingLists[index].Items.Zip(shopping.Wishes, (item, wish) =>
                item with { Fulfilled = wish.Quantity - shopping.GetRemaining(wish) }).ToArray()
        };
        Write(farm, ledger, day);
    }

    internal void RecordDiningSale(Farm farm, Sale sale) => RecordSale(farm, sale, dining: true);

    internal static int DiningCovers(Farm farm)
    {
        if (!int.TryParse(farm.modData.GetValueOrDefault(DiningCoversKey), out int covers))
        {
            HashSet<Guid> restaurants = FarmRestaurant.GetBuildings(farm)
                .Where(building => !FarmRestaurant.IsBar(building))
                .Select(building => building.id.Value).ToHashSet();
            covers = Read(farm).Days.SelectMany(day => day.Sales)
                .Count(sale => sale.BuildingId is Guid buildingId && restaurants.Contains(buildingId));
            farm.modData[DiningCoversKey] = covers.ToString();
        }

        return covers;
    }

    internal void RecordSale(Farm farm, Sale sale, bool dining = false, MarketShopping.Wish? wish = null)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        if (dining && !day.Visitors.Contains(sale.Buyer))
            day.Visitors.Add(sale.Buyer);
        day.Sales.Add(sale);
        if (wish is not null && day.ShoppingLists.Find(list => !list.Finished && list.Buyer == sale.Buyer) is { } visit)
        {
            int index = Array.FindIndex(visit.Items, item => item.ItemId == wish.ItemId);
            if (index >= 0)
            {
                WantedItem item = visit.Items[index];
                visit.Items[index] = item with { Fulfilled = item.Fulfilled.GetValueOrDefault() + sale.Quantity };
            }
        }
        Write(farm, ledger with { LastSale = sale }, day);
        bool restaurantSale = dining && sale.BuildingId is Guid buildingId
            && FarmRestaurant.GetBuildings(farm).Any(building => building.id.Value == buildingId && !FarmRestaurant.IsBar(building));
        if (restaurantSale && int.TryParse(farm.modData.GetValueOrDefault(DiningCoversKey), out int covers))
            farm.modData[DiningCoversKey] = (covers + 1).ToString();
        else if (restaurantSale)
            farm.modData[DiningCoversKey] = "1";
    }

    internal void RecordOrderDelivery(Farm farm, OrderDelivery delivery)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        day.OrderDeliveries.Add(delivery);
        Write(farm, ledger, day);
    }

    internal void RecordShoppingNote(Farm farm, ShoppingNote note)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        day.ShoppingNotes.Add(note);
        Write(farm, ledger, day);
    }

    internal string GetLastSaleText() => Read(Game1.getFarm()).LastSale is Sale sale
        ? FormatSale(sale)
        : translation.Get("market-retail.no-sales");

    internal DailyView GetDailyView(bool yesterday)
    {
        WorldDate? date = GetLedgerDate(yesterday);
        if (date is null)
            return new DailyView(translation.Get("market-ledger.before-start"), Array.Empty<string>(), Array.Empty<string>());

        Day day = GetDay(Read(Game1.getFarm()), date.TotalDays);
        string summary = translation.Get("market-ledger.summary", new
        {
            date = FormatDate(date),
            visitors = day.Visitors.Count,
            sales = day.Sales.Sum(sale => sale.Quantity),
            retailRevenue = day.Sales.Sum(sale => sale.Price),
            orderRevenue = day.OrderDeliveries.Sum(delivery => (long)delivery.Reward)
        });
        string[] transactions = FormatTransactions(day.Sales).Concat(day.OrderDeliveries.Select(FormatOrder)).ToArray();
        string[] demand = day.ShoppingLists.Select(list => FormatShoppingList(list, day.Sales))
            .Concat(day.ShoppingNotes.Where(note => note.Result == ShoppingResult.Substitute).Distinct()
                .Select(note => translation.Get("market-ledger.shopping-substitute", new
                {
                    buyer = BuyerName(note.Buyer), item = GardenProcessing.DisplayName(note.ItemId, note.ItemName)
                }).ToString())).ToArray();
        return new DailyView(summary, transactions, demand);
    }

    internal BranchView GetBranchView(Building building, bool yesterday)
    {
        WorldDate? date = GetLedgerDate(yesterday);
        if (date is null)
            return new BranchView(translation.Get("market-ledger.before-start"), Array.Empty<string>(), null);

        Day day = GetDay(Read(Game1.getFarm()), date.TotalDays);
        Guid buildingId = building.id.Value;
        Sale[] sales = day.Sales.Where(sale => sale.BuildingId == buildingId).ToArray();
        StockItem[]? items = yesterday ? day.ClosingStock?.GetValueOrDefault(buildingId) : GetStock(building);
        string summary = translation.Get("market-ledger.branch-summary", new
        {
            date = FormatDate(date), buyers = sales.Select(sale => sale.Buyer).Distinct().Count(),
            sales = sales.Sum(sale => sale.Quantity), revenue = sales.Sum(sale => sale.Price)
        });
        string[]? stock = items?.Select(item => translation.Get("market-ledger.branch-stock-line", new
        {
            item = GardenProcessing.DisplayName(item.ItemId, item.ItemName),
            quality = translation.Get($"market-retail.quality-{item.Quality}").ToString(), item.Quantity
        }).ToString()).ToArray();
        return new BranchView(summary, FormatTransactions(sales).ToArray(), stock);
    }

    internal Settlement GetSettlement(bool yesterday)
    {
        WorldDate? date = GetLedgerDate(yesterday);
        if (date is null)
            return new Settlement(translation.Get("market-ledger.before-start"), Array.Empty<string>());

        Day day = GetDay(Read(Game1.getFarm()), date.TotalDays);
        long retail = day.Sales.Sum(sale => sale.Price);
        long orders = day.OrderDeliveries.Sum(order => (long)order.Reward);
        long construction = day.ConstructionExpenses.Sum(expense => (long)expense.Amount);
        string shipping = day.ShippingRevenue is long revenue
            ? translation.Get("market-ledger.gold", new { amount = revenue })
            : translation.Get(yesterday ? "market-ledger.shipping-unknown" : "market-ledger.shipping-pending");
        string summary = translation.Get("market-ledger.settlement", new
        {
            date = FormatDate(date), retail, orders, shipping, construction,
            balance = retail + orders + day.ShippingRevenue.GetValueOrDefault() - construction
        });
        string[] expenses = day.ConstructionExpenses.Select(expense => translation.Get("market-ledger.construction-line", new
        {
            name = expense.BuildingName, amount = expense.Amount
        }).ToString()).ToArray();
        return new Settlement(summary, expenses);
    }

    private static StockItem[]? GetStock(Building building)
    {
        if (building.GetIndoors() is not GameLocation room)
            return null;

        IEnumerable<Object> stock = FarmShop.IsShop(building)
            ? MarketStock.GetStockForQuotes(room).Where(MarketStock.CanDisplay)
            : FarmRestaurant.PrepStock(room).Where(item => FarmRestaurant.CanServe(room, item.QualifiedItemId));
        return stock.Where(item => item.Stack > 0)
            .GroupBy(item => (Id: GardenProcessing.MarketId(item), item.Quality))
            .Select(group => new StockItem(group.Key.Id, group.First().DisplayName, group.Key.Quality, group.Sum(item => item.Stack)))
            .OrderBy(item => item.ItemName, StringComparer.CurrentCulture).ThenBy(item => item.Quality).ToArray();
    }

    private IEnumerable<string> FormatTransactions(IEnumerable<Sale> sales) => sales.GroupBy(sale => (sale.Buyer, sale.ItemId, sale.Quality))
        .Select(group => translation.Get("market-ledger.sale-line", new
        {
            buyer = BuyerName(group.Key.Buyer), item = GardenProcessing.DisplayName(group.Key.ItemId, group.First().ItemName),
            quality = translation.Get($"market-retail.quality-{group.Key.Quality}").ToString(),
            count = group.Sum(sale => sale.Quantity), total = group.Sum(sale => sale.Price)
        }).ToString());

    private string FormatOrder(OrderDelivery delivery)
    {
        if (delivery.ContractBuyer is string buyer)
            return translation.Get("market-ledger.contract-line", new
            {
                buyer = BuyerName(buyer), item = delivery.ContractItemName ?? GusOrder.GetItemName(delivery.ItemId), delivery.Quantity, delivery.Reward
            });
        if (delivery.CommissionKey is string key)
            return translation.Get("market-ledger.commission-line", new { commission = translation.Get(key).ToString(), delivery.Reward });
        return translation.Get("market-ledger.order-line", new { item = GusOrder.GetItemName(delivery.ItemId), delivery.Quantity, delivery.Reward });
    }

    private static WorldDate? GetLedgerDate(bool yesterday)
    {
        var date = new WorldDate(Game1.Date);
        if (!yesterday)
            return date;
        if (date.TotalDays == 0)
            return null;
        date.TotalDays--;
        return date;
    }

    private static string FormatDate(WorldDate date) => Utility.getDateStringFor(date.DayOfMonth, date.SeasonIndex, date.Year);

    internal string[] GetStockPlan(Farm farm, bool yesterday)
    {
        Ledger ledger = Read(farm);
        int today = Game1.Date.TotalDays;
        Day previous = GetDay(ledger, today - 1);
        IEnumerable<WantedItem> items = yesterday
            ? previous.ShoppingLists.Where(list => list.Finished).DistinctBy(list => list.Buyer)
                .SelectMany(list => list.Items.Select(item => item with
                {
                    Quantity = item.Quantity - (item.Fulfilled ?? CountBought(previous.Sales, list.Buyer, item.ItemId))
                }))
            : GetExpectedDemand(farm, ledger, GetDay(ledger, today));

        var inventory = FarmShop.GetBuildings(farm).Select(FarmShop.GetInterior).OfType<GameLocation>().Append(farm)
            .SelectMany(room => MarketStock.GetStockForQuotes(room, openStandsOnly: true)).Where(MarketStock.CanDisplay)
            .GroupBy(item => MarketShopping.NormalizeItemId(GardenProcessing.MarketId(item)))
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Stack));
        string[] featured = yesterday ? Array.Empty<string>() : GardenMarket.Today.Featured;
        return items.Where(item => item.Quantity > 0 && !MarketShopping.IsMarnieMeat(item.ItemId))
            .GroupBy(item => MarketShopping.NormalizeItemId(item.ItemId))
            .Select(group => new { id = group.Key, item = FormatWantedName(group.Key, group.First().ItemName),
                count = group.Sum(item => item.Quantity), stock = inventory.GetValueOrDefault(group.Key) })
            .OrderByDescending(entry => featured.Contains(entry.id)).ThenByDescending(entry => entry.count)
            .ThenBy(entry => entry.item, StringComparer.CurrentCulture)
            .Select(entry => translation.Get(yesterday ? "market-ledger.stock-line" : "market-ledger.stock-needed", new
            {
                entry.item, entry.count, entry.stock, missing = Math.Max(0, entry.count - entry.stock)
            }).ToString()).ToArray();
    }

    private static IEnumerable<WantedItem> GetExpectedDemand(Farm farm, Ledger ledger, Day today)
    {
        if (!RetailVillagers.IsRetailDay)
            yield break;

        foreach (ShoppingList visit in today.ShoppingLists.Where(list => !list.Finished))
        {
            foreach (WantedItem item in visit.Items)
                yield return item with { Quantity = item.Quantity - (item.Fulfilled ?? CountBought(today.Sales, visit.Buyer, item.ItemId)) };
        }
        foreach (NPC npc in GetRetailRotation(ledger)
            .Where(npc => !today.Visitors.Contains(npc.Name) && RetailVillagers.CanVisitToday(npc, farm)))
        {
            var shopping = new MarketShopping(npc, GetFollowUps(ledger, npc.Name, today.TotalDays));
            foreach (MarketShopping.Wish wish in shopping.Wishes)
                yield return new WantedItem(wish.ItemId, GardenProcessing.DisplayName(wish.ItemId), wish.Quantity, wish.FollowUp);
        }
    }

    private string FormatShoppingList(ShoppingList list, List<Sale> sales)
    {
        string buyer = BuyerName(list.Buyer);
        var lines = list.Items.Select(wanted =>
        {
            int bought = wanted.Fulfilled ?? CountBought(sales, list.Buyer, wanted.ItemId);
            string item = FormatWantedName(MarketShopping.NormalizeItemId(wanted.ItemId), wanted.ItemName);
            if (wanted.FollowUp)
                item = translation.Get("market-ledger.follow-up", new { item });
            return translation.Get(list.Finished ? "market-ledger.wanted-result" : "market-ledger.wanted-progress", new
            {
                item,
                wanted.Quantity, bought, missing = Math.Max(0, wanted.Quantity - bought)
            }).ToString();
        });
        return translation.Get("market-ledger.shopping-list", new { buyer, items = string.Join("^", lines) });
    }

    private string FormatWantedName(string id, string fallback) => id switch
    {
        "(O)176" => translation.Get("market-ledger.wanted-eggs"),
        "(O)184" => translation.Get("market-ledger.wanted-milk"),
        _ => GardenProcessing.DisplayName(id, fallback)
    };

    private static int CountBought(List<Sale> sales, string buyer, string itemId) =>
        sales.Where(sale => sale.Buyer == buyer && MarketShopping.Matches(itemId, sale.ItemId)).Sum(sale => sale.Quantity);

    private string BuyerName(string buyer)
    {
        if (buyer == "tsxwslk.CommerceMod_Texas")
            return translation.Get("market-visitor.texas");
        if (buyer.StartsWith(RestaurantGuests.LunchBuyerPrefix, StringComparison.Ordinal))
            return translation.Get("restaurant.guest", new { number = buyer[RestaurantGuests.LunchBuyerPrefix.Length..] });
        if (buyer.StartsWith(RestaurantGuests.DinnerBuyerPrefix, StringComparison.Ordinal))
            return translation.Get("restaurant.dinner-guest", new { number = buyer[RestaurantGuests.DinnerBuyerPrefix.Length..] });
        if (buyer.StartsWith(RestaurantGuests.BarBuyerPrefix, StringComparison.Ordinal))
            return translation.Get("bar.guest", new { number = buyer[RestaurantGuests.BarBuyerPrefix.Length..] });
        return Game1.getCharacterFromName(buyer)?.displayName ?? buyer;
    }

    private string FormatSale(Sale sale) => translation.Get("market-retail.receipt", new
    {
        date = Utility.getDateStringFor(sale.Day, sale.Season, sale.Year),
        buyer = BuyerName(sale.Buyer),
        item = GardenProcessing.DisplayName(sale.ItemId, sale.ItemName),
        quality = translation.Get($"market-retail.quality-{sale.Quality}").ToString(),
        sale.Price, sale.Quantity
    });

    private static Day GetDay(Ledger ledger, int totalDays) => ledger.Days.Find(day => day.TotalDays == totalDays)
        ?? new Day(totalDays, new List<string>(), new List<Sale>());

    private static Ledger Read(Farm farm)
    {
        Ledger? ledger = ReadData<Ledger>(farm, LedgerKey);
        if (ledger is not null)
            return ledger;

        Sale? lastSale = ReadData<Sale>(farm, LegacySaleKey);
        var days = new List<Day>();
        if (lastSale is not null)
        {
            int totalDays = new WorldDate(lastSale.Year, (Season)lastSale.Season, lastSale.Day).TotalDays;
            days.Add(new Day(totalDays, new List<string> { lastSale.Buyer }, new List<Sale> { lastSale }));
        }
        return new Ledger(days, lastSale);
    }

    private static T? ReadData<T>(Farm farm, string key) where T : class
    {
        if (!farm.modData.TryGetValue(key, out string? data))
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

    private static void Write(Farm farm, Ledger ledger, Day day)
    {
        int today = Game1.Date.TotalDays;
        ledger.Days.RemoveAll(entry => entry.TotalDays < today - 1 || entry.TotalDays > today || entry.TotalDays == day.TotalDays);
        ledger.Days.Add(day);
        farm.modData[LedgerKey] = JsonSerializer.Serialize(ledger);
        farm.modData.Remove(LegacySaleKey);
    }
}
