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
        ("Gus", ContractGoods.Kind.Processed), ("Pierre", ContractGoods.Kind.Crop), ("Marnie", ContractGoods.Kind.Animal)
    };

    private readonly MapControlsConfig config;
    private readonly MarketLedger ledger;
    private readonly ITranslationHelper translation;
    private Dictionary<string, Contract>? offers;
    private int offerDay = -1;
    private bool offerCornucopia;

    internal sealed record Batch(int Opens, int Due, string ItemId, string ItemName, string? Flavor, int Quantity, int Reward,
        int? Delivered = null)
    {
        internal bool Accepts(Item? item) => item is Object obj &&
            ContractGoods.NormalizeAnimal(obj.QualifiedItemId) == ItemId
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
        if (offers is not null && offerDay == today && offerCornucopia == cornucopia)
            return offers;

        var candidates = new ContractGoods(cornucopia);
        var pools = Enumerable.Range(1, Weeks).Select(week => candidates.GetForDeadline(today + week * DaysPerWeek)).ToArray();
        var generated = new Dictionary<string, Contract>();
        foreach ((string buyer, ContractGoods.Kind preferred) in Buyers)
        {
            var random = Utility.CreateRandom(Game1.uniqueIDForThisGame, today, (int)preferred);
            var batches = new List<Batch>(Weeks);
            var used = new HashSet<(string, string?)>();
            for (int week = 0; week < Weeks; week++)
            {
                ContractGoods.Good[] pool = pools[week];
                if (pool.Length == 0)
                    break;

                var unused = pool.Where(good => !used.Contains((good.ItemId, good.Flavor))).ToArray();
                if (unused.Length == 0)
                    unused = pool;
                var primary = unused.Where(good => good.Category == preferred).ToArray();
                var available = primary.Length > 0 && (week == 0 || random.Next(3) != 0) ? primary : unused;
                ContractGoods.Good item = available[random.Next(available.Length)];
                used.Add((item.ItemId, item.Flavor));
                int quantity = item.Category == ContractGoods.Kind.Crop ? random.Next(4, 7) : random.Next(2, 4);
                quantity = Math.Min(quantity, item.MaxQuantity);
                int reward = (int)Math.Min(int.MaxValue, ((long)item.Price * quantity * 125 + 99) / 100);
                batches.Add(new Batch(today + week * DaysPerWeek + 1, today + (week + 1) * DaysPerWeek,
                    item.ItemId, item.Name, item.Flavor, quantity, reward));
            }
            if (batches.Count == Weeks)
                generated.Add(buyer, new Contract(today, batches.ToArray()));
        }
        offerDay = today;
        offerCornucopia = cornucopia;
        return offers = generated;
    }

    internal bool HasAvailableOffer() => GusOrder.GetStarterOrder() is { Delivered: true }
        && Buyers.Any(entry => CanSign(Read(entry.Buyer), Game1.Date.TotalDays)) && GetOffers().Count > 0;

    internal void Open(Action? back, Action reopen, CommerceServicesMenu.Option[] tabs, int selectedTab)
    {
        int today = Game1.Date.TotalDays;
        bool unlocked = GusOrder.GetStarterOrder() is { Delivered: true };
        var options = unlocked ? Buyers.Select(entry => new CommerceServicesMenu.Option(BuyerName(entry.Buyer),
            () => OpenBuyer(entry.Buyer, reopen), Subtitle: Status(Read(entry.Buyer), today))).ToArray()
            : Array.Empty<CommerceServicesMenu.Option>();
        Game1.activeClickableMenu = new CommerceServicesMenu(translation.Get("services.commerce-board"), translation.Get("services.back"),
            back, options, translation.Get(unlocked ? "contracts.intro" : "contracts.locked"), tabs: tabs, selectedTab: selectedTab);
        Game1.playSound("bigSelect");
    }

    private string Status(Contract? contract, int today) => translation.Get(contract is null ? "contracts.new"
        : contract.IsActive(today) ? "contracts.active" : contract.Cancelled is not null ? "contracts.cancelled" : "contracts.ended");

    private void OpenBuyer(string buyer, Action back, bool showPrevious = false)
    {
        if (!MarketStock.IsCommerceFarmHost() || GusOrder.GetStarterOrder() is not { Delivered: true })
            return;
        int today = Game1.Date.TotalDays;
        Contract? previous = Read(buyer);
        Contract? offer = !showPrevious && CanSign(previous, today) ? GetOffers().GetValueOrDefault(buyer) : null;
        Contract? visible = offer ?? previous;
        string title = Title(buyer);
        if (visible is null)
        {
            Show(title, translation.Get("contracts.no-offer"), back);
            return;
        }

        var options = new List<CommerceServicesMenu.Option>();
        Batch? current = offer is null ? visible.Next(today) : null;
        string description = string.Join("^^", visible.Batches.Select((batch, index) => FormatBatch(visible, batch, index, today, offer is not null)));
        if (offer is not null)
        {
            options.Add(new(translation.Get("contracts.sign"), () =>
            {
                if (MarketStock.IsCommerceFarmHost() && Game1.Date.TotalDays == offer.Signed
                    && CanSign(Read(buyer), offer.Signed) && ReferenceEquals(GetOffers().GetValueOrDefault(buyer), offer))
                {
                    Write(buyer, offer);
                    SyncJournal();
                    Game1.playSound("questcomplete");
                }
                OpenBuyer(buyer, back);
            }));
            if (previous is not null)
                options.Add(new(translation.Get("contracts.previous"), () => OpenBuyer(buyer, () => OpenBuyer(buyer, back), true)));
        }
        else if (current is not null)
        {
            int held = Game1.player.Items.Where(current.Accepts).Sum(item => item.Stack);
            bool opened = current.Opens <= today;
            bool ready = opened && held >= current.Quantity;
            string deliveryStatus = opened
                ? translation.Get("contracts.held", new { held, current.Quantity })
                : translation.Get("contracts.opens-on", new { date = CommerceBoard.FormatDate(current.Opens) });
            options.Add(new(translation.Get("contracts.deliver"), () =>
            {
                TryDeliver(buyer, visible.Signed, current);
                OpenBuyer(buyer, back);
            }, Tint: new Color(166, 222, 155), Subtitle: deliveryStatus, Enabled: ready));
            options.Add(new(translation.Get("contracts.cancel"), () => Show(title, translation.Get("contracts.cancel-prompt"),
                () => OpenBuyer(buyer, back), new CommerceServicesMenu.Option(translation.Get("services.confirm"), () =>
                {
                    if (MarketStock.IsCommerceFarmHost() && Read(buyer) is Contract latest && latest.Signed == visible.Signed
                        && latest.IsActive(Game1.Date.TotalDays))
                    {
                        Write(buyer, latest with { Cancelled = Game1.Date.TotalDays });
                        SyncJournal();
                    }
                    OpenBuyer(buyer, back);
                }))));
        }
        Show(title, description, back, options.ToArray());
    }

    private void TryDeliver(string buyer, int signed, Batch requested)
    {
        if (!MarketStock.IsCommerceFarmHost() || Read(buyer) is not Contract contract || contract.Signed != signed
            || contract.Next(Game1.Date.TotalDays) is not Batch batch || batch != requested || batch.Opens > Game1.Date.TotalDays)
            return;

        Item[] items = Game1.player.Items.Where(batch.Accepts).OrderBy(item => item.Quality).ToArray();
        if (items.Sum(item => item.Stack) < batch.Quantity)
        {
            Game1.showRedMessage(translation.Get("commission.missing"));
            return;
        }

        int today = Game1.Date.TotalDays;
        Batch[] updated = contract.Batches.Select(entry => entry == batch ? entry with { Delivered = today } : entry).ToArray();
        int remaining = batch.Quantity;
        foreach (Item item in items)
        {
            int taken = Math.Min(remaining, item.Stack);
            Game1.player.Items.Reduce(item, taken);
            remaining -= taken;
            if (remaining == 0)
                break;
        }
        Write(buyer, contract with { Batches = updated });
        Game1.player.Money = (int)Math.Min(int.MaxValue, (long)Game1.player.Money + batch.Reward);
        ledger.RecordOrderDelivery(Game1.getFarm(), new MarketLedger.OrderDelivery(batch.ItemId, batch.Quantity, batch.Reward,
            ContractBuyer: buyer, ContractItemName: ItemName(batch)));
        SyncJournal();
        Game1.playSound("coin");
        Game1.showGlobalMessage(translation.Get("gus-order.delivery-paid", new { batch.Reward }));
    }

    private void SyncJournal()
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
            CommerceJournal.Track(id, Title(buyer), objective, objective);
        }
    }

    private string FormatBatch(Contract contract, Batch batch, int index, int today, bool preview)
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
    private string Title(string buyer) => translation.Get("contracts.title", new { buyer = BuyerName(buyer) });
    private string ItemName(Batch batch)
    {
        if (batch.Flavor is not null)
            return batch.ItemName;
        if (batch.ItemId == "(O)176")
            return GusOrder.GetItemName(batch.ItemId);
        if (batch.ItemId == "(O)184")
            return translation.Get("market-ledger.wanted-milk");
        return ItemRegistry.GetData(batch.ItemId)?.DisplayName ?? batch.ItemName;
    }

    private void Show(string title, string description, Action back, params CommerceServicesMenu.Option[] options) =>
        Game1.activeClickableMenu = new CommerceServicesMenu(title, translation.Get("services.back"), back, options, description,
            fitDescription: true);
}
