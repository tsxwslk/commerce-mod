using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Enchantments;
using StardewValley.Extensions;
using StardewValley.Locations;
using StardewValley.Menus;
using StardewValley.Objects;
using StardewValley.SpecialOrders;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class CommerceServices
{
    private const int EnchantmentPrice = 5000;
    private const int VillagersPerPage = 6;
    private readonly ITranslationHelper translation;
    private readonly MarketRetail marketRetail;
    private readonly CommerceBoard commerceBoard;

    public CommerceServices(IModHelper helper, MarketRetail marketRetail)
    {
        translation = helper.Translation;
        this.marketRetail = marketRetail;
        commerceBoard = new CommerceBoard(translation, helper.GameContent);
        GameLocation.RegisterTileAction("tsxwslk.CommerceMod_Board", (location, _, who, _) =>
        {
            if (location != Game1.getFarm() || !who.IsLocalPlayer || !MarketStock.IsCommerceFarmHost())
                return false;
            commerceBoard.Open(OpenGusOrder);
            return true;
        });
    }

    internal void SyncCommissionJournal() => commerceBoard.SyncJournal();

    public void OpenFromShortcut()
    {
        if (GetCurrentShop() is not null || marketRetail.GetFacingTable() is not null)
            OpenMarket();
        else
            Open();
    }

    public void Open()
    {
        var options = new List<CommerceServicesMenu.Option>
        {
            Option("calendar", () => Game1.activeClickableMenu = new Billboard()),
            Option("boards", OpenBoards),
            Option("shops", OpenShops),
            Option("villagers", () => OpenVillagers(0)),
            Option("walnuts", ShowWalnutHint),
            Option("enchant", OpenEnchantments)
        };
        if (Game1.GetFarmTypeID() == ModEntry.CommerceFarmId)
            options.Add(Option("market-retail", OpenMarket));
        ShowMenu("title", null, options.ToArray());
    }

    private void OpenMarket()
    {
        var options = new List<CommerceServicesMenu.Option>();
        GameLocation? shop = GetCurrentShop();
        if (shop is not null)
        {
            bool open = FarmShop.IsOpen(shop);
            options.Add(new(Text(open ? "farm-shop-close" : "farm-shop-open"), () =>
            {
                FarmShop.Toggle(shop);
                OpenMarket();
            }, open ? new Color(166, 222, 155) : new Color(244, 170, 159)));
        }
        else if (marketRetail.GetFacingTable() is Furniture table)
        {
            bool open = MarketRetail.IsOpen(table);
            options.Add(new(Text(open ? "market-close" : "market-open"), () =>
            {
                marketRetail.Toggle(table);
                OpenMarket();
            }, open ? new Color(166, 222, 155) : new Color(244, 170, 159)));
        }
        options.Add(Option("market-prices", OpenMarketPrices));
        options.Add(Option("market-receipt", () => ShowDialogue(new List<string> { marketRetail.Ledger.GetLastSaleText() })));
        options.Add(Option("market-ledger", () => OpenMarketLedger()));
        ShowMenu(shop is null ? "market-retail" : "farm-shop", Open, options.ToArray());
    }

    private static GameLocation? GetCurrentShop() => MarketStock.IsCommerceFarmHost()
        && FarmShop.GetBuildings(Game1.getFarm()).Any(building => FarmShop.GetInterior(building) == Game1.currentLocation)
        ? Game1.currentLocation : null;

    private void OpenMarketPrices()
    {
        var cards = Game1.player.Items.OfType<Object>()
            .Concat(MarketStock.GetStockForQuotes(GetCurrentShop() ?? Game1.getFarm()))
            .Where(MarketStock.CanDisplay)
            .GroupBy(item => item.QualifiedItemId)
            .Select(items =>
            {
                Object icon = items.First();
                int percent = MarketPrice.GetPercent(items.Key);
                var qualities = items.GroupBy(item => item.Quality).OrderBy(group => group.Key)
                    .Select(quality =>
                    {
                        int[] prices = quality.Select(MarketStock.GetPrice).ToArray();
                        int minimum = prices.Min();
                        int maximum = prices.Max();
                        return new MarketPricesMenu.QualityPrices(quality.Key,
                            FormatPriceRange(minimum, maximum),
                            FormatPriceRange(MarketPrice.GetSalePrice(minimum, percent), MarketPrice.GetSalePrice(maximum, percent)));
                    }).ToArray();
                string names = string.Join('\n', items.Select(item => item.DisplayName).Distinct());
                return new MarketPricesMenu.Card((Object)icon.getOne(), names, percent - 100, qualities);
            })
            .OrderByDescending(card => card.Change)
            .ThenBy(card => card.Names, StringComparer.CurrentCulture)
            .ToArray();

        Game1.activeClickableMenu = new MarketPricesMenu(cards, translation, OpenMarket);
        Game1.playSound("bigSelect");
    }

    private static string FormatPriceRange(int minimum, int maximum) => minimum == maximum ? $"{minimum}" : $"{minimum}–{maximum}";

    private void OpenMarketLedger(bool yesterday = false)
    {
        MarketLedger.DailyView day = marketRetail.Ledger.GetDailyView(yesterday);
        Action reopen = () => OpenMarketLedger(yesterday);
        var options = new List<CommerceServicesMenu.Option>();
        if (day.Transactions.Length > 0)
            options.Add(Option("market-transactions", () => OpenLedgerDetails("market-transactions", day.Transactions, 4, reopen)));
        if (day.Demand.Length > 0)
            options.Add(Option("market-demand", () => OpenLedgerDetails("market-demand", day.Demand, 2, reopen, separator: "^^")));
        options.Add(Option("market-stock-plan", () => OpenStockPlan(reopen, yesterday)));
        options.Add(Option(yesterday ? "market-today" : "market-yesterday", () => OpenMarketLedger(!yesterday)));
        ShowDetailedMenu(Text("market-ledger"), day.Summary, OpenMarket, options.ToArray());
    }

    private void OpenStockPlan(Action back, bool yesterday)
    {
        string[] lines = marketRetail.Ledger.GetStockPlan(Game1.getFarm(), yesterday);
        string title = Text(yesterday ? "market-stock-yesterday" : "market-stock-today");
        string description = lines.Length > 0 ? string.Join("^", lines)
            : translation.Get(yesterday ? "market-ledger.no-shortages" : "market-ledger.no-expected-demand");
        ShowDetailedMenu(title, description, back,
            Option(yesterday ? "market-stock-today" : "market-stock-yesterday", () => OpenStockPlan(back, !yesterday)));
    }

    private void OpenLedgerDetails(string titleKey, string[] lines, int pageSize, Action back, string separator = "^", int page = 0)
    {
        int pageCount = (lines.Length + pageSize - 1) / pageSize;
        string title = Text(titleKey);
        var options = new List<CommerceServicesMenu.Option>();
        if (page > 0)
            options.Add(Option("previous-page", () => OpenLedgerDetails(titleKey, lines, pageSize, back, separator, page - 1)));
        if (page + 1 < pageCount)
            options.Add(Option("next-page", () => OpenLedgerDetails(titleKey, lines, pageSize, back, separator, page + 1)));
        if (pageCount > 1)
            title = $"{title} {page + 1}/{pageCount}";
        ShowDetailedMenu(title, string.Join(separator, lines.Skip(page * pageSize).Take(pageSize)), back, options.ToArray());
    }

    private void OpenGusOrder(Action back)
    {
        string title = Text("gus-board-entry");
        GusOrder.Order? starter = GusOrder.GetStarterOrder();
        GusOrder.Order? order = starter;
        var options = new List<CommerceServicesMenu.Option>();

        if (starter is { Delivered: true })
        {
            title = translation.Get("gus-order.weekly-title");
            GusOrder.WeeklyOrders weekly = GusOrder.GetWeeklyOrders();
            order = weekly.Current;
            GusOrder.Order receipt = weekly.LastReceipt ?? starter;
            string receiptTitle = translation.Get("services.completed-entry", new { title = Text("order-receipt") });
            options.Add(new CommerceServicesMenu.Option(Text("order-receipt"), () => ShowDetailedMenu(receiptTitle, translation.Get("gus-order.receipt", new
            {
                item = GusOrder.GetItemName(receipt.ItemId), receipt.Quantity, receipt.Reward
            }), () => OpenGusOrder(back)), Completed: true));
        }

        if (order is { IsExpired: false, Delivered: false })
        {
            string description = translation.Get("gus-order.active", new
            {
                item = GusOrder.GetItemName(order.ItemId), order.Quantity, order.Reward,
                due = FormatDate(order.DueDay),
                held = Game1.player.Items.Where(order.Accepts).Sum(item => item.Stack)
            });
            ShowDetailedMenu(title, description, back, options.ToArray());
            return;
        }

        if (GusOrder.GetOffer() is not GusOrder.Offer offer)
        {
            string status = starter is { Delivered: true }
                ? translation.Get("gus-order.weekly-wait", new { date = FormatDate(GusOrder.GetNextWeeklyDay(starter)) })
                : translation.Get("gus-order.locked");
            ShowDetailedMenu(title, status, back, options.ToArray());
            return;
        }

        string details = translation.Get(offer.WeekStartDay is null ? "gus-order.offer" : "gus-order.weekly-offer", new
        {
            item = GusOrder.GetItemName(offer.ItemId), offer.Quantity, offer.Reward, due = FormatDate(offer.DueDay)
        });
        if (order is { IsExpired: true })
            details = translation.Get("gus-order.expired") + "^" + details;
        options.Insert(0, Option("order-accept", () =>
        {
            if (GusOrder.TryAccept(offer))
                Game1.showGlobalMessage(translation.Get("gus-order.accepted"));
            OpenGusOrder(back);
        }));
        ShowDetailedMenu(title, details, back, options.ToArray());
    }

    private static string FormatDate(int days)
    {
        var date = new WorldDate { TotalDays = days };
        return Utility.getDateStringFor(date.DayOfMonth, date.SeasonIndex, date.Year);
    }

    private void OpenBoards()
    {
        var options = new List<CommerceServicesMenu.Option>();
        if (MarketStock.IsCommerceFarmHost())
            options.Add(Option("commerce-board", () => commerceBoard.Open(OpenGusOrder, OpenBoards)));
        options.Add(Option("daily", () =>
            {
                Game1.RefreshQuestOfTheDay();
                Game1.activeClickableMenu = new Billboard(dailyQuest: true);
            }));
        options.Add(Option("special", () => OpenOrders("", SpecialOrder.IsSpecialOrdersBoardUnlocked())));
        options.Add(Option("qi", () => OpenOrders("Qi", Game1.netWorldState.Value.GoldenWalnutsFound >= 100)));
        ShowMenu("boards", Open, options.ToArray());
    }

    private void OpenShops()
    {
        ShowMenu("shops", Open,
            Shop("pierre", "SeedShop", "Pierre"),
            Shop("robin", "Carpenter", "Robin"),
            Shop("clint", "Blacksmith", "Clint"),
            Shop("marnie", "AnimalShop", "Marnie"),
            Shop("willy", "FishShop", "Willy"),
            Shop("gus", "Saloon", "Gus"));
    }

    private void OpenOrders(string board, bool unlocked)
    {
        if (unlocked)
            Game1.activeClickableMenu = new SpecialOrdersBoard(board);
        else
            Game1.showGlobalMessage(Text("board-locked"));
    }

    private void OpenVillagers(int page)
    {
        List<SocialPage.SocialEntry> villagers = new SocialPage(0, 0, 800, 600).SocialEntries
            .Where(entry => entry.IsMet && entry.Character is NPC npc && npc.CanReceiveGifts())
            .OrderBy(entry => entry.DisplayName, StringComparer.CurrentCulture)
            .ToList();
        if (villagers.Count == 0)
        {
            Game1.showGlobalMessage(Text("no-villagers"));
            return;
        }

        page = Math.Clamp(page, 0, (villagers.Count - 1) / VillagersPerPage);
        var options = villagers.Skip(page * VillagersPerPage).Take(VillagersPerPage)
            .Select(entry => new CommerceServicesMenu.Option(entry.DisplayName, () => OpenVillager(entry, villagers, page)))
            .ToList();
        if (page > 0)
            options.Add(Option("previous-page", () => OpenVillagers(page - 1)));
        if ((page + 1) * VillagersPerPage < villagers.Count)
            options.Add(Option("next-page", () => OpenVillagers(page + 1)));

        ShowMenu("villagers", Open, options.ToArray());
    }

    private void OpenVillager(SocialPage.SocialEntry entry, List<SocialPage.SocialEntry> villagers, int page)
    {
        var npc = (NPC)entry.Character;
        Object? gift = Game1.player.ActiveObject;
        var giftLabel = gift is not null && IsOrdinaryGift(gift)
            ? translation.Get("services.send-taste", new { taste = Text($"taste-{npc.getGiftTasteForThisItem(gift)}") }).ToString()
            : Text("send-gift");
        ShowTitledMenu(entry.DisplayName, () => OpenVillagers(page),
            Option("gift-history", () => Game1.activeClickableMenu = new ProfileMenu(entry, villagers)
            {
                exitFunction = () => OpenVillager(entry, villagers, page)
            }),
            Option("loved-gifts", () => ShowLovedGifts(npc)),
            new(giftLabel, () => ConfirmGift(entry, villagers, page, gift)));
    }

    private void ShowLovedGifts(NPC npc)
    {
        string[] names = ItemRegistry.GetObjectTypeDefinition().GetAllData()
            .Where(item => !item.IsErrorItem)
            .Select(item => ItemRegistry.Create(item.QualifiedItemId)).OfType<Object>()
            .Where(item => IsOrdinaryGift(item) && npc.getGiftTasteForThisItem(item) == NPC.gift_taste_love)
            .Select(item => item.DisplayName).Distinct().OrderBy(name => name, StringComparer.CurrentCulture).ToArray();
        List<string> pages = names.Chunk(8).Select(items => string.Join(Text("gift-separator"), items)).ToList();
        if (pages.Count == 0)
            pages.Add(Text("no-loved-gifts"));
        ShowDialogue(pages);
    }

    private void ConfirmGift(SocialPage.SocialEntry entry, List<SocialPage.SocialEntry> villagers, int page, Object? gift)
    {
        var npc = (NPC)entry.Character;
        if (gift is null || !ReferenceEquals(gift, Game1.player.ActiveObject) || !IsOrdinaryGift(gift))
        {
            Game1.showGlobalMessage(Text("hold-gift"));
            return;
        }

        int taste = npc.getGiftTasteForThisItem(gift);
        if (taste is not (NPC.gift_taste_love or NPC.gift_taste_like))
        {
            Game1.showGlobalMessage(Text("gift-disliked"));
            return;
        }

        ShowTitledMenu(translation.Get("services.confirm-gift", new { npc = entry.DisplayName, item = gift.DisplayName }),
            () => OpenVillager(entry, villagers, page), Option("confirm", () => SendGift(npc, gift)));
    }

    private void SendGift(NPC npc, Object gift)
    {
        Farmer player = Game1.player;
        if (!ReferenceEquals(gift, player.ActiveObject) || !npc.CanReceiveGifts())
        {
            Game1.showGlobalMessage(Text("unavailable"));
            return;
        }

        Game1.activeClickableMenu = null;
        if (!npc.tryToReceiveActiveObject(player))
            Game1.showGlobalMessage(Text("unavailable"));
    }

    private static bool IsOrdinaryGift(Object gift) => gift.canBeGivenAsGift()
        && !gift.IsBreakableStone()
        && !ItemContextTagManager.HasBaseTag(gift.QualifiedItemId, "not_giftable")
        && gift.QualifiedItemId is not ("(O)458" or "(O)460" or "(O)808" or "(O)809");

    private void ShowWalnutHint()
    {
        if (Game1.getLocationFromName("IslandHut") is not IslandHut hut)
        {
            Game1.showGlobalMessage(Text("unavailable"));
            return;
        }

        hut.ShowNutHint();
        int found = Game1.netWorldState.Value.GoldenWalnutsFound;
        string status = translation.Get("services.walnut-progress", new { found = Math.Min(found, 130) });
        string hint = hut.hintDialogues.Count > 1 ? hut.hintDialogues[1] : Text("no-walnut-hint");
        ShowDialogue(new List<string> { status + "^" + hint });
    }

    private void OpenEnchantments()
    {
        if (Game1.player.CurrentTool is not Tool tool)
        {
            Game1.showGlobalMessage(Text("enchant-unavailable"));
            return;
        }

        CommerceServicesMenu.Option[] options = BaseEnchantment.GetAvailableEnchantmentsForItem(tool)
            .Where(enchantment => !enchantment.IsForge() && !enchantment.IsSecondaryEnchantment())
            .Select(enchantment => new CommerceServicesMenu.Option(enchantment.GetDisplayName(), () => ConfirmEnchantment(tool, enchantment)))
            .ToArray();
        if (options.Length == 0)
        {
            Game1.showGlobalMessage(Text("enchant-unavailable"));
            return;
        }

        ShowTitledMenu(tool.DisplayName, Open, options);
    }

    private void ConfirmEnchantment(Tool tool, BaseEnchantment enchantment)
    {
        ShowTitledMenu(translation.Get("services.enchant-price", new { enchantment = enchantment.GetDisplayName(), price = EnchantmentPrice }),
            OpenEnchantments, Option("confirm", () => ApplyEnchantment(tool, enchantment)));
    }

    private void ApplyEnchantment(Tool tool, BaseEnchantment enchantment)
    {
        Farmer player = Game1.player;
        if (player.Money < EnchantmentPrice)
        {
            Game1.showGlobalMessage(Text("enchant-no-money"));
            return;
        }

        if (!ReferenceEquals(player.CurrentTool, tool) || !enchantment.CanApplyTo(tool) || !tool.CanAddEnchantment(enchantment) || !tool.AddEnchantment(enchantment))
        {
            Game1.showGlobalMessage(Text("enchant-unavailable"));
            return;
        }

        player.Money -= EnchantmentPrice;
        tool.previousEnchantments.Insert(0, enchantment.GetName());
        while (tool.previousEnchantments.Count > 2)
            tool.previousEnchantments.RemoveAt(tool.previousEnchantments.Count - 1);
        Game1.stats.Increment("timesEnchanted");
        Open();
        Game1.playSound("discoverMineral");
        Game1.showGlobalMessage(Text("enchanted"));
    }

    private static void ShowDialogue(List<string> pages)
    {
        Game1.activeClickableMenu = null;
        Game1.drawObjectDialogue(pages);
    }

    private CommerceServicesMenu.Option Shop(string label, string shopId, string owner) => Option(label, () =>
    {
        if (!Utility.TryOpenShopMenu(shopId, owner))
            Game1.showGlobalMessage(Text("unavailable"));
    });

    private CommerceServicesMenu.Option Option(string label, Action action) => new(Text(label), action);

    private string Text(string key) => translation.Get($"services.{key}");

    private void ShowMenu(string title, Action? back, params CommerceServicesMenu.Option[] options)
        => ShowTitledMenu(Text(title), back, options);

    private void ShowTitledMenu(string title, Action? back, params CommerceServicesMenu.Option[] options)
        => ShowDetailedMenu(title, null, back, options);

    private void ShowDetailedMenu(string title, string? description, Action? back, params CommerceServicesMenu.Option[] options)
    {
        Game1.activeClickableMenu = new CommerceServicesMenu(title, Text("back"), back, options, description);
        Game1.playSound("bigSelect");
    }
}
