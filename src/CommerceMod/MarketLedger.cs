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

    internal sealed record Sale(int Year, int Season, int Day, string Buyer, string ItemId, string ItemName, int Quality, int Price);
    internal sealed record OrderDelivery(string ItemId, int Quantity, int Reward);
    internal sealed record Day(int TotalDays, List<string> Visitors, List<Sale> Sales, int? LastArrivalMinute = null)
    {
        public List<OrderDelivery> OrderDeliveries { get; init; } = new();
    }
    private sealed record Ledger(List<Day> Days, Sale? LastSale);

    internal MarketLedger(ITranslationHelper translation) => this.translation = translation;

    internal Day GetToday(Farm farm) => GetDay(Read(farm), Game1.Date.TotalDays);

    internal void RecordArrival(Farm farm, string buyer, int minute)
    {
        Ledger ledger = Read(farm);
        Day day = GetDay(ledger, Game1.Date.TotalDays);
        day.Visitors.Add(buyer);
        Write(farm, ledger, day with { LastArrivalMinute = minute });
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

    internal string GetLastSaleText() => Read(Game1.getFarm()).LastSale is Sale sale
        ? FormatSale(sale)
        : translation.Get("market-retail.no-sales");

    internal List<string> GetDailyPages(bool yesterday)
    {
        var date = new WorldDate(Game1.Date);
        if (yesterday && date.TotalDays == 0)
            return new List<string> { translation.Get("market-ledger.before-start") };
        if (yesterday)
            date.TotalDays--;

        Day day = GetDay(Read(Game1.getFarm()), date.TotalDays);
        string dateLabel = Utility.getDateStringFor(date.DayOfMonth, date.SeasonIndex, date.Year);
        var pages = new List<string>
        {
            translation.Get("market-ledger.summary", new
            {
                date = dateLabel,
                visitors = day.Visitors.Count,
                sales = day.Sales.Count,
                retailRevenue = day.Sales.Sum(sale => (long)sale.Price),
                orderRevenue = day.OrderDeliveries.Sum(delivery => (long)delivery.Reward)
            })
        };
        pages.AddRange(day.Sales.Select(FormatSale));
        pages.AddRange(day.OrderDeliveries.Select(delivery => translation.Get("market-ledger.gus-delivery", new
        {
            date = dateLabel, item = GusOrder.GetItemName(delivery.ItemId), delivery.Quantity, delivery.Reward
        }).ToString()));
        return pages;
    }

    private string FormatSale(Sale sale) => translation.Get("market-retail.receipt", new
    {
        date = Utility.getDateStringFor(sale.Day, sale.Season, sale.Year),
        buyer = Game1.getCharacterFromName(sale.Buyer)?.displayName ?? sale.Buyer,
        item = ItemRegistry.GetData(sale.ItemId)?.DisplayName ?? sale.ItemName,
        quality = translation.Get($"market-retail.quality-{sale.Quality}").ToString(),
        sale.Price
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
