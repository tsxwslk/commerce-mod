using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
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

    internal CommerceServices(IModHelper helper, MarketRetail marketRetail, ProcurementContracts contracts)
    {
        translation = helper.Translation;
        this.marketRetail = marketRetail;
        commerceBoard = new CommerceBoard(translation, helper.GameContent, marketRetail.Ledger, contracts);
        GameLocation.RegisterTileAction("tsxwslk.CommerceMod_Board", (location, _, who, _) =>
        {
            if (location != Game1.getFarm() || !who.IsLocalPlayer || !MarketStock.IsCommerceFarmHost())
                return false;
            commerceBoard.Open();
            return true;
        });
    }

    internal void SyncCommissionJournal() => commerceBoard.SyncJournal();
    internal CommerceBoard Board => commerceBoard;

    public void OpenFromShortcut()
    {
        if (FarmRestaurant.CurrentRoom() is GameLocation diningRoom)
            OpenDiningMenu(diningRoom);
        else if (GetCurrentShop() is not null || marketRetail.GetFacingTable() is not null)
            OpenMarket();
        else
            Open();
    }

    private void OpenDiningMenu(GameLocation room)
    {
        if (FarmRestaurant.CurrentRoom() != room || room.ParentBuilding is not Building building)
            return;

        Action reopen = () => OpenDiningMenu(room);
        bool open = FarmRestaurant.IsOpen(room);
        bool bar = FarmRestaurant.IsBar(room.ParentBuilding);
        var options = BusinessOptions(room, open, () => FarmRestaurant.ToggleOpen(room), reopen);
        options.Add(Option("restaurant-prep-chests", () => OpenPrepChests(room, 0)));
        options.Add(Option(bar ? "bar-drinks" : "restaurant-dishes", () => OpenDiningDishes(room)));
        options.Add(Option("branch-ledger", () => OpenBranchLedger(building, false, reopen)));
        string venue = bar ? "bar" : "restaurant";
        ShowDetailedMenu(Text(venue + "-menu"), translation.Get($"{venue}.dining-{(open ? "open" : "closed")}"), Open, options.ToArray());
    }

    private void OpenDiningDishes(GameLocation room)
    {
        if (FarmRestaurant.CurrentRoom() != room)
            return;

        Game1.activeClickableMenu = new RestaurantDishesMenu(room, translation, () => OpenDiningMenu(room));
        Game1.playSound("bigSelect");
    }

    private void OpenPrepChests(GameLocation room, int page)
    {
        if (FarmRestaurant.CurrentRoom() != room)
            return;

        const int pageSize = 6;
        var chests = FarmRestaurant.Chests(room).ToArray();
        page = Math.Clamp(page, 0, Math.Max(0, (chests.Length - 1) / pageSize));
        var options = new List<CommerceServicesMenu.Option>();
        foreach (Chest chest in chests.Skip(page * pageSize).Take(pageSize))
        {
            bool selected = FarmRestaurant.IsPrepChest(chest);
            var tile = chest.TileLocation.ToPoint();
            string title = translation.Get("chest-browser.entry", new { chest = chest.DisplayName, x = tile.X, y = tile.Y });
            options.Add(new(title, () =>
            {
                if (FarmRestaurant.CurrentRoom() == room && FarmRestaurant.Chests(room).Contains(chest))
                    FarmRestaurant.TogglePrepChest(chest);
                OpenPrepChests(room, page);
            }, Subtitle: translation.Get(selected ? "restaurant.prep-selected" : "restaurant.prep-unselected")));
        }
        if (page > 0)
            options.Add(Option("previous-page", () => OpenPrepChests(room, page - 1)));
        if ((page + 1) * pageSize < chests.Length)
            options.Add(Option("next-page", () => OpenPrepChests(room, page + 1)));
        ShowDetailedMenu(Text("restaurant-prep-chests"),
            translation.Get(FarmRestaurant.IsBar(room.ParentBuilding) ? "bar.prep-hint" : "restaurant.prep-hint"),
            () => OpenDiningMenu(room), options.ToArray());
    }

    public void Open()
    {
        var options = new List<CommerceServicesMenu.Option>
        {
            Option("boards", OpenBoards),
            Option("shops", OpenShops)
        };
        if (Game1.GetFarmTypeID() == ModEntry.CommerceFarmId)
            options.Add(Option("market-retail", OpenMarket));
        if (MarketStock.IsCommerceFarmHost())
            options.Insert(0, Option("commerce-board", () => commerceBoard.Open(Open)));
        ShowMenu("title", null, options.ToArray());
    }

    private void OpenMarket()
    {
        var options = new List<CommerceServicesMenu.Option>();
        GameLocation? shop = GetCurrentShop();
        if (shop?.ParentBuilding is Building building)
        {
            options.AddRange(BusinessOptions(shop, FarmShop.IsOpen(shop), () => FarmShop.Toggle(shop), OpenMarket));
            options.Add(Option("restaurant-menu", () => OpenRestaurantMenu(shop)));
            options.Add(Option("branch-ledger", () => OpenBranchLedger(building, false, OpenMarket)));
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

    private List<CommerceServicesMenu.Option> BusinessOptions(GameLocation room, bool open, Action toggle, Action back)
    {
        var options = new List<CommerceServicesMenu.Option>();
        bool automatic = BusinessHours.IsAutomatic(room);
        if (!automatic)
        {
            options.Add(new(Text(open ? "farm-shop-close" : "farm-shop-open"), () =>
            {
                if (Game1.currentLocation == room)
                    toggle();
                back();
            }, open ? new Color(166, 222, 155) : new Color(244, 170, 159)));
        }
        options.Add(new(Text("business-hours"), () => OpenBusinessHours(room, back),
            Subtitle: automatic ? Text(open ? "business-auto-open" : "business-auto-closed") : null));
        return options;
    }

    private void OpenBusinessHours(GameLocation room, Action back)
    {
        if (Game1.currentLocation != room)
            return;

        bool automatic = BusinessHours.IsAutomatic(room);
        BusinessHours.Window window = BusinessHours.GetWindow(room);
        string description = translation.Get("business-hours.summary", new
        {
            mode = Text(automatic ? "business-automatic" : "business-manual"),
            opening = BusinessHours.FormatTime(window.Opening), closing = BusinessHours.FormatTime(window.Closing)
        });
        ShowDetailedMenu(Text("business-hours"), description, back,
            Option(automatic ? "business-use-manual" : "business-use-automatic", () =>
            {
                if (Game1.currentLocation == room)
                    BusinessHours.SetAutomatic(room, !automatic);
                OpenBusinessHours(room, back);
            }),
            Option("business-opening", () => OpenBusinessHourChoice(room, window, true, back)),
            Option("business-closing", () => OpenBusinessHourChoice(room, window, false, back)));
    }

    private void OpenBusinessHourChoice(GameLocation room, BusinessHours.Window window, bool opening, Action back, int? page = null)
    {
        const int pageSize = 8;
        int first = opening ? BusinessHours.Earliest : window.Opening;
        int last = opening ? window.Closing : BusinessHours.Latest;
        int[] times = Enumerable.Range(first / 100, last / 100 - first / 100 + 1)
            .SelectMany(hour => Enumerable.Range(0, 6).Select(slot => hour * 100 + slot * 10))
            .Where(time => (opening ? time >= first && time < last : time > first && time <= last)).ToArray();
        int[] hours = times.Select(time => time / 100 * 100).Distinct().ToArray();
        int current = page ?? Array.IndexOf(hours, (opening ? window.Opening : window.Closing) / 100 * 100) / pageSize;
        string title = opening ? "business-opening" : "business-closing";
        var options = hours.Skip(current * pageSize).Take(pageSize).Select(hour => new CommerceServicesMenu.Option(
            translation.Get("business-hours.hour", new { hour = hour / 100 }), () => ChooseMinute(hour))).ToList();
        if (current > 0)
            options.Add(Option("previous-page", () => OpenBusinessHourChoice(room, window, opening, back, current - 1)));
        if ((current + 1) * pageSize < hours.Length)
            options.Add(Option("next-page", () => OpenBusinessHourChoice(room, window, opening, back, current + 1)));
        ShowMenu(title, () => OpenBusinessHours(room, back), options.ToArray());

        void ChooseMinute(int hour)
        {
            var minutes = times.Where(time => time / 100 == hour / 100).Select(time => new CommerceServicesMenu.Option(
                BusinessHours.FormatTime(time), () =>
                {
                    if (Game1.currentLocation == room)
                        BusinessHours.SaveWindow(room, opening ? window with { Opening = time } : window with { Closing = time });
                    OpenBusinessHours(room, back);
                })).ToArray();
            ShowMenu(title, () => OpenBusinessHourChoice(room, window, opening, back, current), minutes);
        }
    }

    private static GameLocation? GetCurrentShop() => MarketStock.IsCommerceFarmHost()
        && FarmShop.GetBuildings(Game1.getFarm()).Any(building => FarmShop.GetInterior(building) == Game1.currentLocation)
        ? Game1.currentLocation : null;

    private void OpenRestaurantMenu(GameLocation shop, string? dishId = null)
    {
        if (GetCurrentShop() != shop)
            return;

        string[] dishes = CommerceBoard.GetLearnedSeasonalDishes().ToArray();
        if (dishes.Length == 0)
        {
            ShowDetailedMenu(Text("restaurant-menu"), translation.Get("restaurant.locked"), OpenMarket);
            return;
        }

        if (dishes.Length > 1 && dishId is null)
        {
            ShowMenu("restaurant-menu", OpenMarket, dishes.Select(id => new CommerceServicesMenu.Option(
                ItemRegistry.GetDataOrErrorItem(id).DisplayName, () => OpenRestaurantMenu(shop, id))).ToArray());
            return;
        }

        string selected = dishId ?? dishes[0];
        string dish = ItemRegistry.GetDataOrErrorItem(selected).DisplayName;
        Farmer player = Game1.player;
        Furniture? listed = MarketStock.FindMenuTable(shop, selected);
        Object? display = listed?.heldObject.Value;
        int held = player.Items.CountId(selected);
        int stock = listed is null || display is null ? 0 : MarketStock.CountAvailable(shop, listed, display,
            int.MaxValue, MarketPrice.GetSalePrice(display));
        string status = translation.Get(listed is null ? "restaurant.unlisted" : "restaurant.listed", new { dish, held, stock });
        string text = status + "^" + translation.Get("restaurant.stock-hint");
        var options = new List<CommerceServicesMenu.Option>();
        if (listed is not null)
        {
            options.Add(new(translation.Get("restaurant.remove"), () =>
            {
                if (GetCurrentShop() == shop && !MarketStock.TryRemoveMenuDish(shop, listed, selected, player))
                    Game1.showRedMessage(translation.Get("restaurant.inventory-full"));
                OpenRestaurantMenu(shop, selected);
            }));
        }
        else if (held > 0)
        {
            options.Add(new(translation.Get("restaurant.list"), () =>
            {
                if (GetCurrentShop() == shop && !MarketStock.TryListMenuDish(shop, selected, player))
                    Game1.showRedMessage(translation.Get("restaurant.no-table"));
                OpenRestaurantMenu(shop, selected);
            }));
        }
        ShowDetailedMenu(Text("restaurant-menu"), text, dishes.Length > 1 ? () => OpenRestaurantMenu(shop) : OpenMarket, options.ToArray());
    }

    private void OpenMarketPrices()
    {
        var cards = Game1.player.Items.OfType<Object>()
            .Concat(MarketStock.GetStockForQuotes(GetCurrentShop() ?? Game1.getFarm()))
            .Where(MarketStock.CanDisplay)
            .GroupBy(GardenProcessing.MarketId)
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

    private void OpenMarketLedger(bool yesterday = false, Action? back = null)
    {
        MarketLedger.DailyView day = marketRetail.Ledger.GetDailyView(yesterday);
        Action reopen = () => OpenMarketLedger(yesterday, back);
        var options = new List<CommerceServicesMenu.Option>();
        if (day.Transactions.Length > 0)
            options.Add(Option("market-transactions", () => OpenLedgerDetails("market-transactions", day.Transactions, 4, reopen)));
        if (day.Demand.Length > 0)
            options.Add(Option("market-demand", () => OpenLedgerDetails("market-demand", day.Demand, 2, reopen, separator: "^^")));
        options.Add(Option("market-stock-plan", () => OpenStockPlan(reopen, yesterday)));
        if (MarketLedger.GetBranches(Game1.getFarm()).Any())
            options.Add(Option("branch-ledger", () => OpenBranchPicker(yesterday, reopen)));
        options.Add(Option("market-settlement", () => OpenSettlement(yesterday, reopen)));
        options.Add(Option(yesterday ? "market-today" : "market-yesterday", () => OpenMarketLedger(!yesterday, back)));
        ShowDetailedMenu(Text("market-ledger"), day.Summary, back ?? OpenMarket, options.ToArray());
    }

    private string BranchName(Building building) => translation.Get("market-ledger.branch-name", new
    {
        type = Text(FarmShop.IsShop(building) ? "farm-shop" : FarmRestaurant.IsBar(building) ? "branch-bar" : "branch-restaurant"),
        x = building.tileX.Value, y = building.tileY.Value
    });

    private void OpenBranchPicker(bool yesterday, Action back, int page = 0)
    {
        const int pageSize = 6;
        Building[] branches = MarketLedger.GetBranches(Game1.getFarm())
            .OrderBy(building => building.tileY.Value).ThenBy(building => building.tileX.Value).ToArray();
        var options = branches.Skip(page * pageSize).Take(pageSize).Select(building => new CommerceServicesMenu.Option(
            BranchName(building), () => OpenBranchLedger(building, yesterday, () => OpenBranchPicker(yesterday, back, page)))).ToList();
        if (page > 0)
            options.Add(Option("previous-page", () => OpenBranchPicker(yesterday, back, page - 1)));
        if ((page + 1) * pageSize < branches.Length)
            options.Add(Option("next-page", () => OpenBranchPicker(yesterday, back, page + 1)));
        ShowMenu("branch-ledger", back, options.ToArray());
    }

    private void OpenBranchLedger(Building building, bool yesterday, Action back)
    {
        MarketLedger.BranchView day = marketRetail.Ledger.GetBranchView(building, yesterday);
        Action reopen = () => OpenBranchLedger(building, yesterday, back);
        var options = new List<CommerceServicesMenu.Option>();
        if (day.Transactions.Length > 0)
            options.Add(Option("market-transactions", () => OpenLedgerDetails("market-transactions", day.Transactions, 4, reopen)));
        string stockLabel = yesterday ? "branch-closing-stock" : "branch-current-stock";
        options.Add(Option(stockLabel, () =>
        {
            if (day.Stock is { Length: > 0 } stock)
                OpenLedgerDetails(stockLabel, stock, 6, reopen);
            else
                ShowDetailedMenu(Text(stockLabel), translation.Get(day.Stock is null ? "market-ledger.stock-unknown" : "market-ledger.stock-empty"), reopen);
        }));
        options.Add(Option(yesterday ? "market-today" : "market-yesterday", () => OpenBranchLedger(building, !yesterday, back)));
        ShowDetailedMenu(BranchName(building), day.Summary, back, options.ToArray());
    }

    private void OpenSettlement(bool yesterday, Action back)
    {
        MarketLedger.Settlement day = marketRetail.Ledger.GetSettlement(yesterday);
        var options = new List<CommerceServicesMenu.Option>();
        if (day.Expenses.Length > 0)
            options.Add(Option("market-construction-expenses", () => OpenLedgerDetails("market-construction-expenses",
                day.Expenses, 6, () => OpenSettlement(yesterday, back))));
        options.Add(Option(yesterday ? "market-today" : "market-yesterday", () => OpenSettlement(!yesterday, back)));
        ShowDetailedMenu(Text("market-settlement"), day.Summary, back, options.ToArray());
    }

    private void OpenStockPlan(Action back, bool yesterday, int page = 0)
    {
        const int pageSize = 8;
        string[] lines = marketRetail.Ledger.GetStockPlan(Game1.getFarm(), yesterday);
        int pageCount = Math.Max(1, (lines.Length + pageSize - 1) / pageSize);
        page = Math.Clamp(page, 0, pageCount - 1);
        string title = Text(yesterday ? "market-stock-yesterday" : "market-stock-today");
        if (pageCount > 1)
            title = $"{title} {page + 1}/{pageCount}";
        string description = lines.Length > 0 ? string.Join("^", lines.Skip(page * pageSize).Take(pageSize))
            : translation.Get(yesterday ? "market-ledger.no-shortages" : "market-ledger.no-expected-demand");
        if (!yesterday && GardenMarket.Today.Forecast(translation) is string forecast)
            description = forecast + "^" + description;
        var options = new List<CommerceServicesMenu.Option>
        {
            Option(yesterday ? "market-stock-today" : "market-stock-yesterday", () => OpenStockPlan(back, !yesterday))
        };
        if (page > 0)
            options.Add(Option("previous-page", () => OpenStockPlan(back, yesterday, page - 1)));
        if (page + 1 < pageCount)
            options.Add(Option("next-page", () => OpenStockPlan(back, yesterday, page + 1)));
        Game1.activeClickableMenu = new CommerceServicesMenu(title, Text("back"), back, options.ToArray(), description, fitDescription: true);
        Game1.playSound("bigSelect");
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

    private void OpenBoards()
    {
        var options = new List<CommerceServicesMenu.Option>();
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
