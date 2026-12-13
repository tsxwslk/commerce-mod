using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class ProcurementContracts
{
    private const int Weeks = 4;
    private const int DaysPerWeek = 7;
    private const string SaveKey = "tsxwslk.CommerceMod/ProcurementContracts/";
    private const string QuestPrefix = "tsxwslk.CommerceMod_ProcurementContract_";
    private static readonly (string Buyer, ContractGoods.Kind Preferred)[] Buyers =
    {
        ("Gus", ContractGoods.Kind.Processed), ("Pierre", ContractGoods.Kind.Crop), ("Marnie", ContractGoods.Kind.Animal),
        ("Evelyn", ContractGoods.Kind.Garden)
    };

    private readonly MapControlsConfig config;
    private readonly MarketLedger ledger;
    private readonly ITranslationHelper translation;
    private Dictionary<string, Contract>? offers;
    private int offerDay = -1;
    private bool offerCornucopia;
    private GardenMarket? offerGarden;

    internal sealed record Batch(int Opens, int Due, string ItemId, string ItemName, string? Flavor, int Quantity, int Reward,
        int? Delivered = null)
    {
        internal bool Accepts(Item? item) => item is Object obj &&
            (ContractGoods.NormalizeAnimal(obj.QualifiedItemId) == ItemId || GardenProcessing.MarketId(obj) == ItemId)
            && (Flavor is null || ItemRegistry.QualifyItemId(obj.GetPreservedItemId()) == Flavor);
    }

    internal sealed record Contract(int Signed, Batch[] Batches, int? Cancelled = null)
    {
        internal bool IsActive(int today) => Cancelled is null && Batches.Any(batch => batch.Delivered is null && today <= batch.Due);
        internal Batch? Next(int today) => Cancelled is null
            ? Batches.FirstOrDefault(batch => batch.Delivered is null && today <= batch.Due) : null;
    }

    internal ProcurementContracts(IModHelper helper, MapControlsConfig config, MarketLedger ledger)
    {
        this.config = config;
        this.ledger = ledger;
        translation = helper.Translation;
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            offers = null;
            SyncJournal();
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => offers = null;
        helper.Events.GameLoop.DayStarted += (_, _) => SyncJournal();
        helper.Events.Content.AssetsInvalidated += (_, e) =>
        {
            if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo("Data/Crops") || name.IsEquivalentTo("Data/Machines")
                || name.IsEquivalentTo("Data/Objects") || name.IsEquivalentTo("Data/Shops")))
                offers = null;
        };
    }

    private static Contract? Read(string buyer)
    {
        if (!Game1.getFarm().modData.TryGetValue(SaveKey + buyer, out string? raw))
            return null;
        try
        {
            Contract? contract = JsonSerializer.Deserialize<Contract>(raw);
            return contract?.Batches is { Length: Weeks } ? contract : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Write(string buyer, Contract contract) => Game1.getFarm().modData[SaveKey + buyer] = JsonSerializer.Serialize(contract);

    private static bool CanSign(Contract? previous, int today) => previous is null
        || (previous.Cancelled is int cancelled ? today > cancelled : today > previous.Batches.Max(batch => batch.Due));

    private Dictionary<string, Contract> GetOffers()
    {
        int today = Game1.Date.TotalDays;
        bool cornucopia = config.IncludeCornucopiaInContracts;
        if (offers is not null && offerDay == today && offerCornucopia == cornucopia && offerGarden == GardenMarket.Today)
            return offers;

        var candidates = new ContractGoods(cornucopia);
        var pools = Enumerable.Range(1, Weeks).Select(week => candidates.GetForDeadline(today + week * DaysPerWeek)).ToArray();
        var generated = new Dictionary<string, Contract>();
        foreach ((string buyer, ContractGoods.Kind preferred) in Buyers)
        {
            var random = Utility.CreateRandom(Game1.uniqueIDForThisGame, today, (int)preferred);
            var batches = new List<Batch>(Weeks);
            var used = new HashSet<(string, string?)>();
            var usedCategories = new HashSet<int>();
            bool garden = preferred == ContractGoods.Kind.Garden;
            for (int week = 0; week < Weeks; week++)
            {
                ContractGoods.Good[] pool = garden ? candidates.GetGardenGoods(today + (week + 1) * DaysPerWeek) : pools[week];
                if (pool.Length == 0)
                    break;

                var unused = pool.Where(good => !used.Contains((good.ItemId, good.Flavor))).ToArray();
                if (unused.Length == 0)
                    unused = pool;
                var available = unused;
                if (garden)
                {
                    var groups = unused.GroupBy(good => good.ItemId == GardenProcessing.EssentialOil
                        ? GardenMarket.OilCategory : GardenMarket.Today.Category(good.ItemId).GetValueOrDefault()).ToArray();
                    var newKinds = groups.Where(group => !usedCategories.Contains(group.Key)).ToArray();
                    if (newKinds.Length > 0)
                        groups = newKinds;
                    var selected = groups[random.Next(groups.Length)];
                    usedCategories.Add(selected.Key);
                    available = selected.ToArray();
                }
                else
                {
                    var primary = unused.Where(good => good.Category == preferred).ToArray();
                    if (primary.Length > 0 && (week == 0 || random.Next(3) != 0))
                        available = primary;
                }
                ContractGoods.Good item = available[random.Next(available.Length)];
                used.Add((item.ItemId, item.Flavor));
                int quantity = item.Category == ContractGoods.Kind.Crop ? random.Next(4, 7) : random.Next(2, 4);
                quantity = Math.Min(quantity, item.MaxQuantity);
                if (garden)
                    candidates.ReserveGardenGoods(item, quantity);
                int reward = (int)Math.Min(int.MaxValue, ((long)item.Price * quantity * 125 + 99) / 100);
                batches.Add(new Batch(today + week * DaysPerWeek + 1, today + (week + 1) * DaysPerWeek,
                    item.ItemId, item.Name, item.Flavor, quantity, reward));
            }
            if (batches.Count == Weeks)
                generated.Add(buyer, new Contract(today, batches.ToArray()));
        }
        offerDay = today;
        offerCornucopia = cornucopia;
        offerGarden = GardenMarket.Today;
        return offers = generated;
    }

    internal IEnumerable<(string Buyer, Contract? Previous, Contract? Offer)> GetListings(bool includeOffers)
    {
        foreach ((string buyer, _) in Buyers)
        {
            Contract? previous = Read(buyer);
            Contract? offer = includeOffers && CanSign(previous, Game1.Date.TotalDays)
                ? GetOffers().GetValueOrDefault(buyer) : null;
            yield return (buyer, previous, offer);
        }
    }

    internal bool Sign(string buyer, Contract offer)
    {
        if (!MarketStock.IsCommerceFarmHost() || GusOrder.GetStarterOrder() is not { Delivered: true }
            || Game1.Date.TotalDays != offer.Signed || !CanSign(Read(buyer), offer.Signed)
            || !ReferenceEquals(GetOffers().GetValueOrDefault(buyer), offer))
            return false;
        Write(buyer, offer);
        SyncJournal();
        return true;
    }

    internal bool Cancel(string buyer, int signed)
    {
        if (!MarketStock.IsCommerceFarmHost() || Read(buyer) is not Contract contract
            || contract.Signed != signed || !contract.IsActive(Game1.Date.TotalDays))
            return false;
        Write(buyer, contract with { Cancelled = Game1.Date.TotalDays });
        SyncJournal();
        return true;
    }

    internal DeliveryGoods Goods(Batch batch) => new(batch.ItemId, batch.Quantity, ItemName(batch), batch.Accepts);

    internal bool TryDeliver(string buyer, int signed, Batch requested, DeliveryPlan plan)
    {
        int today = Game1.Date.TotalDays;
        if (!MarketStock.IsCommerceFarmHost() || Read(buyer) is not Contract contract || contract.Signed != signed
            || contract.Next(today) is not Batch batch || batch != requested || batch.Opens > today
            || !plan.Take(new[] { Goods(batch) }))
            return false;

        Batch[] updated = contract.Batches.Select(entry => entry == batch ? entry with { Delivered = today } : entry).ToArray();
        Write(buyer, contract with { Batches = updated });
        Game1.player.Money = (int)Math.Min(int.MaxValue, (long)Game1.player.Money + batch.Reward);
        ledger.RecordOrderDelivery(Game1.getFarm(), new MarketLedger.OrderDelivery(batch.ItemId, batch.Quantity, batch.Reward,
            ContractBuyer: buyer, ContractItemName: ItemName(batch)));
        SyncJournal();
        return true;
    }

    internal void SyncJournal()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        int today = Game1.Date.TotalDays;
        foreach ((string buyer, _) in Buyers)
        {
            string id = QuestPrefix + buyer;
            Contract? contract = Read(buyer);
            if (contract?.Next(today) is not Batch batch)
            {
                CommerceJournal.Remove(id);
                continue;
            }
            string objective = translation.Get("contracts.journal", new
            {
                item = ItemName(batch), batch.Quantity, start = CommerceBoard.FormatDate(batch.Opens), due = CommerceBoard.FormatDate(batch.Due)
            });
            CommerceJournal.Track(id, Title(buyer), objective, Goods(batch).Progress);
        }
    }

    internal string FormatBatch(Contract contract, Batch batch, int index, int today, bool preview)
    {
        string? state = preview ? null : batch.Delivered is not null ? "delivered"
            : contract.Cancelled is int cancelled && cancelled <= batch.Due ? "cancelled" : today > batch.Due ? "missed"
            : today < batch.Opens ? "upcoming" : "due";
        string goods = translation.Get("contracts.batch-goods", new
        {
            week = index + 1, item = ItemName(batch), batch.Quantity,
            status = state is null ? "" : " · " + translation.Get("contracts." + state)
        });
        string dates = translation.Get("contracts.batch-dates", new
        {
            start = CommerceBoard.FormatDate(batch.Opens), due = CommerceBoard.FormatDate(batch.Due), batch.Reward
        });
        return goods + "^" + dates;
    }

    private string BuyerName(string buyer) => Game1.getCharacterFromName(buyer)?.displayName ?? buyer;
    internal string Title(string buyer) => translation.Get("contracts.title", new { buyer = BuyerName(buyer) });
    private string ItemName(Batch batch)
    {
        if (batch.ItemId == GardenProcessing.EssentialOil && batch.Flavor is string flower)
            return GardenProcessing.DisplayName(GardenProcessing.OilId(flower), batch.ItemName);
        if (batch.Flavor is not null)
            return batch.ItemName;
        if (batch.ItemId == "(O)176")
            return GusOrder.GetItemName(batch.ItemId);
        if (batch.ItemId == "(O)184")
            return translation.Get("market-ledger.wanted-milk");
        return ItemRegistry.GetData(batch.ItemId)?.DisplayName ?? batch.ItemName;
    }

}
