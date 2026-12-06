using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using StardewModdingAPI;
using StardewValley;

namespace CommerceMod;

internal sealed class MarketLedger
{
    private const string LedgerKey = "tsxwslk.CommerceMod/MarketLedger";
    private const string LegacySaleKey = "tsxwslk.CommerceMod/LastMarketSale";
    private readonly ITranslationHelper translation;

    internal sealed record Sale(int Year, int Season, int Day, string Buyer, string ItemId, string ItemName, int Quality, long Price, int Quantity = 1);
    internal enum ShoppingResult { Stock = 0, Substitute = 2 }
    internal sealed record ShoppingNote(string Buyer, string ItemId, string ItemName, ShoppingResult Result);
    internal sealed record WantedItem(string ItemId, string ItemName, int Quantity, bool FollowUp = false);
    internal sealed record ShoppingList(string Buyer, WantedItem[] Items, bool Finished = false);
    internal sealed record OrderDelivery(string ItemId, int Quantity, int Reward);
    internal sealed record Day(int TotalDays, List<string> Visitors, List<Sale> Sales, int? LastArrivalMinute = null)
    {
        public List<OrderDelivery> OrderDeliveries { get; init; } = new();
        public List<ShoppingNote> ShoppingNotes { get; init; } = new();
        public List<ShoppingList> ShoppingLists { get; init; } = new();
    }
    private sealed record Ledger(List<Day> Days, Sale? LastSale);
    internal sealed record DailyView(string Summary, string[] Transactions, string[] Demand);

    internal MarketLedger(ITranslationHelper translation) => this.translation = translation;

    internal Day GetToday(Farm farm) => GetDay(Read(farm), Game1.Date.TotalDays);

    internal void RecordArrival(Farm farm, string buyer, int minute, MarketShopping shopping)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        day.Visitors.Add(buyer);
        day.ShoppingLists.Add(new ShoppingList(buyer, shopping.Wishes
            .Select(wish => new WantedItem(wish.ItemId, ItemRegistry.GetDataOrErrorItem(wish.ItemId).DisplayName, wish.Quantity, wish.FollowUp)).ToArray()));
        Write(farm, ledger, day with { LastArrivalMinute = minute });
    }

    internal IReadOnlyList<MarketShopping.Wish> GetFollowUps(Farm farm, string buyer)
    {
        Day yesterday = GetDay(Read(farm), Game1.Date.TotalDays - 1);
        ShoppingList? list = yesterday.ShoppingLists.FirstOrDefault(entry => entry.Buyer == buyer && entry.Finished);
        if (list is null)
            return Array.Empty<MarketShopping.Wish>();

        var wishes = new List<MarketShopping.Wish>();
        foreach (WantedItem wanted in list.Items)
        {
            int remaining = wanted.Quantity - CountBought(yesterday.Sales, buyer, wanted.ItemId);
            string id = MarketShopping.NormalizeItemId(wanted.ItemId);
            if (!wanted.FollowUp && remaining > 0 && ItemRegistry.Create(id, allowNull: true) is StardewValley.Object item
                && wishes.All(wish => wish.Category != item.Category))
                wishes.Add(new MarketShopping.Wish(id, item.Category, remaining, FollowUp: true));
        }
        return wishes;
    }

    internal void RecordDeparture(Farm farm, string buyer)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        int index = day.ShoppingLists.FindIndex(list => list.Buyer == buyer && !list.Finished);
        if (index < 0)
            return;
        day.ShoppingLists[index] = day.ShoppingLists[index] with { Finished = true };
        Write(farm, ledger, day);
    }

    internal void RecordSale(Farm farm, Sale sale)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        day.Sales.Add(sale);
        Write(farm, ledger with { LastSale = sale }, day);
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
        var date = new WorldDate(Game1.Date);
        if (yesterday && date.TotalDays == 0)
            return new DailyView(translation.Get("market-ledger.before-start"), Array.Empty<string>(), Array.Empty<string>());
        if (yesterday)
            date.TotalDays--;

        Day day = GetDay(Read(Game1.getFarm()), date.TotalDays);
        string dateLabel = Utility.getDateStringFor(date.DayOfMonth, date.SeasonIndex, date.Year);
        string summary = translation.Get("market-ledger.summary", new
        {
            date = dateLabel,
            visitors = day.Visitors.Count,
            sales = day.Sales.Sum(sale => sale.Quantity),
            retailRevenue = day.Sales.Sum(sale => sale.Price),
            orderRevenue = day.OrderDeliveries.Sum(delivery => (long)delivery.Reward)
        });
        string[] transactions = day.Sales.GroupBy(sale => (sale.Buyer, sale.ItemId, sale.Quality))
            .Select(group => translation.Get("market-ledger.sale-line", new
            {
                buyer = BuyerName(group.Key.Buyer), item = ItemRegistry.GetData(group.Key.ItemId)?.DisplayName ?? group.First().ItemName,
                quality = translation.Get($"market-retail.quality-{group.Key.Quality}").ToString(),
                count = group.Sum(sale => sale.Quantity), total = group.Sum(sale => sale.Price)
            }).ToString())
            .Concat(day.OrderDeliveries.Select(delivery => translation.Get("market-ledger.order-line", new
            {
                item = GusOrder.GetItemName(delivery.ItemId), delivery.Quantity, delivery.Reward
            }).ToString())).ToArray();
        string[] demand = day.ShoppingLists.Select(list => FormatShoppingList(list, day.Sales))
            .Concat(day.ShoppingNotes.Where(note => note.Result == ShoppingResult.Substitute).Distinct()
                .Select(note => translation.Get("market-ledger.shopping-substitute", new
                {
                    buyer = BuyerName(note.Buyer), item = ItemRegistry.GetData(note.ItemId)?.DisplayName ?? note.ItemName
                }).ToString())).ToArray();
        return new DailyView(summary, transactions, demand);
    }

    private string FormatShoppingList(ShoppingList list, List<Sale> sales)
    {
        string buyer = BuyerName(list.Buyer);
        var lines = list.Items.Select(wanted =>
        {
            int bought = CountBought(sales, list.Buyer, wanted.ItemId);
            string item = MarketShopping.NormalizeItemId(wanted.ItemId) switch
            {
                "(O)176" => translation.Get("market-ledger.wanted-eggs"),
                "(O)184" => translation.Get("market-ledger.wanted-milk"),
                _ => ItemRegistry.GetData(wanted.ItemId)?.DisplayName ?? wanted.ItemName
            };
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

    private static int CountBought(List<Sale> sales, string buyer, string itemId) =>
        sales.Where(sale => sale.Buyer == buyer && MarketShopping.Matches(itemId, sale.ItemId)).Sum(sale => sale.Quantity);

    private static string BuyerName(string buyer) => Game1.getCharacterFromName(buyer)?.displayName ?? buyer;

    private string FormatSale(Sale sale) => translation.Get("market-retail.receipt", new
    {
        date = Utility.getDateStringFor(sale.Day, sale.Season, sale.Year),
        buyer = Game1.getCharacterFromName(sale.Buyer)?.displayName ?? sale.Buyer,
        item = ItemRegistry.GetData(sale.ItemId)?.DisplayName ?? sale.ItemName,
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
        ledger.Days.RemoveAll(entry => entry.TotalDays < day.TotalDays - 1 || entry.TotalDays >= day.TotalDays);
        ledger.Days.Add(day);
        farm.modData[LedgerKey] = JsonSerializer.Serialize(ledger);
        farm.modData.Remove(LegacySaleKey);
    }
}
