using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace CommerceMod;

internal enum BoardPage { Active, Available, History, Future }
internal enum BoardKind { Unlock, Seasonal, Order, Contract }

internal sealed record BoardEntry(string Id, BoardPage Page, BoardKind Kind, string Title, string Buyer,
    string Story, DeliveryGoods[] Goods, int Gold = 0, int? Due = null, int? Opens = null,
    string Reward = "", string[]? Icons = null, string? Art = null, string? Schedule = null,
    Func<bool>? Accept = null, Func<DeliveryPlan, bool>? Deliver = null, Func<bool>? Cancel = null,
    int? Date = null, bool Missed = false, string Cycle = "", string? Blocked = null)
{
    internal string Notice => Id + Cycle;
    internal bool Waiting => Opens > Game1.Date.TotalDays;
    internal bool Permanent => Kind is BoardKind.Unlock or BoardKind.Seasonal;
    internal bool Ready => Page == BoardPage.Active && !Waiting && Blocked is null && Goods.Length > 0
        && Goods.All(g => g.Held >= g.Count);
    internal int Priority => Waiting ? 5 : Ready ? (Due == Game1.Date.TotalDays ? 0 : 1)
        : Due == Game1.Date.TotalDays ? 2 : Due.HasValue ? 3 : 4;
}

internal sealed partial class CommerceBoard
{
    private const string HistoryKey = "tsxwslk.CommerceMod/BoardHistory";
    private sealed record Receipt(string Id, int? Day, bool Missed, int Gold, string? Item = null,
        int Quantity = 0, string? FlavorName = null, int Week = 0);

    internal Texture2D? Portrait(BoardEntry entry)
    {
        if (entry.Art is string asset)
            return content.DoesAssetExist<Texture2D>(content.ParseAssetName(asset)) ? content.Load<Texture2D>(asset) : null;
        return Game1.getCharacterFromName(entry.Buyer)?.Portrait;
    }

    private static string Buyer(Commission c) => c.TextKey switch
    {
        "bouquet" => "Robin",
        "garden" => "Evelyn",
        "pierre" => "Pierre",
        "marnie" => "Marnie",
        "texas" => "Texas",
        "exusiai" => "Exusiai",
        _ => "Gus"
    };

    private static string[] RewardIcons(Commission c) => c.TextKey switch
    {
        "bouquet" => new[] { "(BC)" + WorkbenchId },
        "garden" => GardenProcessing.Varieties.DistinctBy(v => v.Season).Select(v => v.SeedId).ToArray(),
        "pierre" => SpringSeeds,
        "marnie" => new[] { QuailEggId },
        "jiangnan" => Jiangnan.RewardIcons,
        "meat-tasting" => MarnieMeats.Concat(new[] { "(O)tsxwslk.CommerceMod_ChickenRoast",
            "(O)tsxwslk.CommerceMod_BeefStew", "(O)tsxwslk.CommerceMod_PorkChop" }).ToArray(),
        _ => c.RecipeId is string recipe ? new[] { "(O)" + recipe } : Array.Empty<string>()
    };

    private BoardEntry CommissionEntry(Commission c, BoardPage page)
    {
        Farm farm = Game1.getFarm();
        int today = Game1.Date.TotalDays;
        int? due = page == BoardPage.Active ? GetDueDay(farm, c) : c.Weekly ? today + ArknightsVisitDays - 1
            : c.AvailableSeason.HasValue ? GetSeasonEnd() : null;
        var kind = c.Weekly ? BoardKind.Order : c.AvailableSeason.HasValue ? BoardKind.Seasonal : BoardKind.Unlock;
        string? blocked = null;
        if (c.Prerequisite?.Invoke(farm) == false)
            blocked = c == MeatTasting ? translation.Get("board.covers", new { count = MarketLedger.DiningCovers(farm), total = MarketLedger.StableDiningCovers })
                : Text(c, "prerequisite");
        else if (!c.RewardAvailable())
            blocked = translation.Get("commission.unavailable");
        string story = Text(c, "description", Details(c));
        if (c.Weekly)
            story += "^" + translation.Get("commission.visit-duration");
        string cycle = c.Weekly ? (GetNextOfferDay(farm, c) ?? 0).ToString() : c.AvailableSeason.HasValue ? GetSeasonEnd().ToString() : "";
        return new BoardEntry(c.TextKey, page, kind, Text(c, "title"), Buyer(c), story, Goods(c), c.GoldReward, due,
            Reward: c.Weekly ? "" : Text(c, "reward", Details(c)), Icons: RewardIcons(c), Art: c.PortraitAsset,
            Accept: () => Accept(c), Deliver: plan => TryDeliver(c, plan), Cycle: cycle, Blocked: blocked);
    }

    internal IEnumerable<BoardEntry> Listings(bool includeHistory = true)
    {
        Farm farm = Game1.getFarm();
        int today = Game1.Date.TotalDays;
        foreach (Commission c in Commissions)
        {
            string? state = GetState(farm, c);
            if (state == Accepted)
                yield return CommissionEntry(c, BoardPage.Active);
            else if (CanAccept(farm, c))
                yield return CommissionEntry(c, BoardPage.Available);
            else if (includeHistory && !c.Weekly && state == Completed)
                yield return CommissionEntry(c, BoardPage.History) with { Date = GetLastDelivery(farm, c), Blocked = null };
            else if (includeHistory)
            {
                var future = CommissionEntry(c, BoardPage.Future);
                string? hint = future.Blocked;
                if (c.Weekly && GetNextOfferDay(farm, c) is int next)
                    hint = translation.Get("commerce-board.next-commission", new { date = FormatDate(next) });
                else if (c.AvailableSeason is Season season)
                    hint = translation.Get("board.season", new { season = Utility.getSeasonNameFromNumber((int)season) });
                yield return future with { Blocked = hint, Due = null };
            }
        }

        bool unlocked = GusOrder.GetStarterOrder() is { Delivered: true };
        string title = translation.Get(unlocked ? "gus-order.weekly-title" : "gus-order.journal-title");
        string story = translation.Get(unlocked ? "board.weekly" : "board.starter");
        if (GusOrder.GetActiveOrder() is { } order)
            yield return new BoardEntry("gus", BoardPage.Active, BoardKind.Order, title, "Gus", story,
                new[] { GusOrder.Goods(order.ItemId, order.Quantity) }, order.Reward, order.DueDay,
                Deliver: plan => GusOrder.TryCompleteDelivery(order, plan));
        else if (GusOrder.GetOffer() is { } offer)
            yield return new BoardEntry("gus", BoardPage.Available, BoardKind.Order, title, "Gus", story,
                new[] { GusOrder.Goods(offer.ItemId, offer.Quantity) }, offer.Reward, offer.DueDay,
                Accept: () => GusOrder.TryAccept(offer), Cycle: offer.WeekStartDay?.ToString() ?? offer.ItemId);
        else if (includeHistory)
            yield return new BoardEntry("gus", BoardPage.Future, BoardKind.Order, title, "Gus", story, Array.Empty<DeliveryGoods>(),
                Blocked: unlocked ? translation.Get("gus-order.weekly-wait", new { date = FormatDate(GusOrder.GetNextWeeklyDay(GusOrder.GetStarterOrder()!)) })
                    : translation.Get("gus-order.locked"));

        if (!unlocked && includeHistory)
            yield return new BoardEntry("contracts", BoardPage.Future, BoardKind.Contract, translation.Get("board.contract"),
                "Gus", translation.Get("contracts.intro"), Array.Empty<DeliveryGoods>(), Blocked: translation.Get("contracts.locked"));
        foreach (var (buyer, previous, proposal) in contracts.GetListings(unlocked))
        {
            var contract = proposal ?? previous;
            if (contract is null || !contract.IsActive(today))
                continue;
            var batch = contract.Next(today)!;
            bool preview = proposal is not null;
            string schedule = string.Join("^", contract.Batches.Select((b, i) => contracts.FormatBatch(contract, b, i, today, preview)));
            yield return new BoardEntry("contract-" + buyer, preview ? BoardPage.Available : BoardPage.Active, BoardKind.Contract,
                contracts.Title(buyer), buyer, translation.Get("contracts.intro"), preview ? Array.Empty<DeliveryGoods>() : new[] { contracts.Goods(batch) },
                preview ? 0 : batch.Reward, preview ? null : batch.Due, preview ? null : batch.Opens, Schedule: schedule,
                Accept: () => contracts.Sign(buyer, contract), Deliver: plan => contracts.TryDeliver(buyer, contract.Signed, batch, plan),
                Cancel: () => contracts.Cancel(buyer, contract.Signed), Cycle: previous?.Signed.ToString() ?? "first");
        }
        if (includeHistory)
            foreach (Receipt receipt in ReadHistory())
                yield return HistoryEntry(receipt);
    }

    private static Receipt[] ReadHistory()
    {
        if (!Game1.getFarm().modData.TryGetValue(HistoryKey, out string? raw))
            return Array.Empty<Receipt>();
        try
        {
            return JsonSerializer.Deserialize<Receipt[]>(raw) ?? Array.Empty<Receipt>();
        }
        catch (JsonException)
        {
            return Array.Empty<Receipt>();
        }
    }

    // Capture outgoing batches and expired offers before their save slots are reused.
    internal void UpdateHistory()
    {
        markerTick = 0;
        Farm farm = Game1.getFarm();
        var existing = ReadHistory();
        var history = existing.ToList();
        foreach (Commission c in Commissions)
        {
            if (c.Weekly && (GetLastDelivery(farm, c).HasValue || GetState(farm, c) == Completed))
                history.Add(new(c.TextKey, GetLastDelivery(farm, c), false, c.GoldReward));
            if (GetState(farm, c) == Expired && GetDueDay(farm, c) is int due)
                history.Add(new(c.TextKey, due, true, 0));
        }
        var weekly = GusOrder.GetWeeklyOrders();
        foreach (var order in new[] { GusOrder.GetStarterOrder(), weekly.Current, weekly.LastReceipt })
        {
            if (order is null || (!order.Delivered && !order.IsExpired))
                continue;
            history.Add(new(order.WeekStartDay.HasValue ? "weekly" : "starter", order.Delivered ? order.DeliveredDay : order.DueDay,
                !order.Delivered, order.Delivered ? order.Reward : 0, order.ItemId, order.Quantity));
        }
        foreach (var (buyer, contract, _) in contracts.GetListings(false))
        {
            if (contract is null)
                continue;
            for (int i = 0; i < contract.Batches.Length; i++)
            {
                var b = contract.Batches[i];
                if (b.Delivered is null && (b.Due >= Game1.Date.TotalDays || contract.Cancelled <= b.Due))
                    continue;
                history.Add(new(buyer, b.Delivered ?? b.Due, b.Delivered is null, b.Delivered.HasValue ? b.Reward : 0,
                    b.ItemId, b.Quantity, b.Flavor is null ? null : b.ItemName, i + 1));
            }
        }
        var recent = history.DistinctBy(r => (r.Id, r.Day, r.Missed)).OrderByDescending(r => r.Day).Take(60).ToArray();
        if (!existing.SequenceEqual(recent))
            farm.modData[HistoryKey] = JsonSerializer.Serialize(recent);
    }

    private BoardEntry HistoryEntry(Receipt r)
    {
        string id = $"{r.Id}/{r.Day}/{r.Missed}";
        if (Commissions.FirstOrDefault(c => c.TextKey == r.Id) is Commission c)
            return CommissionEntry(c, BoardPage.History) with { Id = id, Date = r.Day, Gold = r.Gold, Missed = r.Missed, Blocked = null };
        string title = r.Week > 0 ? contracts.Title(r.Id) + " · " + r.Week + "/4"
            : translation.Get(r.Id == "weekly" ? "gus-order.weekly-title" : "gus-order.journal-title");
        var goods = GusOrder.Goods(r.Item!, r.Quantity);
        return new BoardEntry(id, BoardPage.History, r.Week > 0 ? BoardKind.Contract : BoardKind.Order,
            title, r.Week > 0 ? r.Id : "Gus", "", new[] { goods with { Name = r.FlavorName ?? goods.Name } },
            r.Gold, Date: r.Day, Missed: r.Missed);
    }
}
