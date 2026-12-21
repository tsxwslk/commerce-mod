using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Buildings;
using StardewValley.Menus;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class CommerceServices
{
    private readonly ITranslationHelper translation;
    private readonly MarketRetail marketRetail;
    private readonly CommerceBoard commerceBoard;

    internal CommerceServices(IModHelper helper, MarketRetail marketRetail, ProcurementContracts contracts)
    {
        translation = helper.Translation;
        this.marketRetail = marketRetail;
        commerceBoard = new CommerceBoard(translation, helper.GameContent, marketRetail.Ledger, contracts);
        helper.Events.Display.RenderedHud += (_, e) =>
        {
            if (!CanManageHere())
                return;
            Rectangle box = ManageButton;
            Color tint = box.Contains(Game1.getMousePosition(true)) ? Color.Wheat : Color.White;
            IClickableMenu.drawTextureBox(e.SpriteBatch, Game1.menuTexture, new Rectangle(0, 256, 60, 60),
                box.X, box.Y, box.Width, box.Height, tint, 0.55f, drawShadow: false);
            SpriteText.drawStringHorizontallyCenteredAt(e.SpriteBatch, Text("manage-venue"), box.Center.X, box.Y + 15);
        };
        helper.Events.Input.ButtonPressed += (_, e) =>
        {
            if (e.Button != SButton.MouseLeft || helper.Input.IsSuppressed(e.Button) || !CanManageHere()
                || !ManageButton.Contains(Game1.getMousePosition(true)))
                return;
            helper.Input.Suppress(e.Button);
            if (FarmRestaurant.CurrentRoom() is GameLocation diningRoom)
                OpenDiningMenu(diningRoom);
            else
                OpenShop();
        };
    }

    private static readonly Rectangle ManageButton = new(16, 16, 212, 60);

    private static bool CanManageHere() => Context.IsPlayerFree && Game1.displayHUD && !Game1.globalFade
        && !Game1.IsChatting && (GetCurrentShop() != null || FarmRestaurant.CurrentRoom() != null);

    internal void SyncCommissionJournal() => commerceBoard.SyncJournal();
    internal CommerceBoard Board => commerceBoard;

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
        if (bar)
            options.Add(Option("bar-rename", () => RenameDrinkShop(room, building, reopen)));
        string venue = bar ? "bar" : "restaurant";
        string title = FarmRestaurant.DrinkShopName(building) ?? Text(venue + "-menu");
        ShowDetailedMenu(title, translation.Get($"{venue}.dining-{(open ? "open" : "closed")}"), null, options.ToArray());
    }

    private void RenameDrinkShop(GameLocation room, Building building, Action back)
    {
        var menu = new NamingMenu(name =>
        {
            if (FarmRestaurant.CurrentRoom() == room && room.ParentBuilding == building)
                FarmRestaurant.RenameDrinkShop(building, name);
            back();
        }, translation.Get("bar.name-prompt"), FarmRestaurant.DrinkShopName(building) ?? "") { minLength = 0 };
        menu.textBox.textLimit = FarmRestaurant.DrinkShopNameLimit;
        Game1.activeClickableMenu = menu;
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

    internal void OpenFarmStand()
    {
        var options = new List<CommerceServicesMenu.Option>();
        if (marketRetail.GetFacingTable() is Furniture table)
        {
            bool open = MarketRetail.IsOpen(table);
            options.Add(new(Text(open ? "market-close" : "market-open"), () =>
            {
                marketRetail.Toggle(table);
                OpenFarmStand();
            }, open ? new Color(166, 222, 155) : new Color(244, 170, 159)));
        }
        AddReports(options, Game1.getFarm(), OpenFarmStand);
        Game1.activeClickableMenu = new CommerceServicesMenu(Text("market-retail"), Text("back"), null, options.ToArray()) { IsFarmStand = true };
        Game1.playSound("bigSelect");
    }

    private void OpenShop()
    {
        if (GetCurrentShop() is not GameLocation shop || shop.ParentBuilding is not Building building)
            return;
        var options = BusinessOptions(shop, FarmShop.IsOpen(shop), () => FarmShop.Toggle(shop), OpenShop);
        options.Add(Option("restaurant-menu", () => OpenRestaurantMenu(shop)));
        options.Add(Option("branch-ledger", () => OpenBranchLedger(building, false, OpenShop)));
        AddReports(options, shop, OpenShop);
        ShowMenu("farm-shop", null, options.ToArray());
    }

    private void AddReports(List<CommerceServicesMenu.Option> options, GameLocation location, Action back)
    {
        options.Add(Option("market-prices", () => OpenMarketPrices(location, back)));
        options.Add(Option("market-receipt", () => ShowDialogue(new List<string> { marketRetail.Ledger.GetLastSaleText() })));
        options.Add(Option("market-ledger", () => OpenMarketLedger(false, back)));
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
        string? subtitle = null;
        if (automatic)
        {
            var window = BusinessHours.GetWindow(room);
            string hours = $"{BusinessHours.FormatTime(window.Opening)}–{BusinessHours.FormatTime(window.Closing)}";
            subtitle = $"{Text(open ? "business-auto-open" : "business-auto-closed")} · {hours}";
        }
        options.Add(new(Text("business-hours"), () => OpenBusinessHours(room, back), Subtitle: subtitle));
        return options;
    }

    private void OpenBusinessHours(GameLocation room, Action back)
    {
        if (Game1.currentLocation != room)
            return;

        bool automatic = BusinessHours.IsAutomatic(room);
        BusinessHours.Window window = BusinessHours.GetWindow(room);
        string description = translation.Get(FarmRestaurant.IsBar(room.ParentBuilding) ? "bar.hours-summary" : "business-hours.summary", new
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
        // Start drink shops at 09:00 even for saved evening schedules. Earlier hours stay on the previous page.
        int anchor = opening && FarmRestaurant.IsBar(room.ParentBuilding)
            ? Math.Max(0, Array.IndexOf(hours, BusinessHours.DrinkShopOpening)) : 0;
        int selected = Array.IndexOf(hours, (opening ? window.Opening : window.Closing) / 100 * 100);
        int current = page ?? (anchor > 0 ? 0 : selected / pageSize);
        int start = Math.Max(0, anchor + current * pageSize);
        int end = Math.Min(hours.Length, anchor + (current + 1) * pageSize);
        string title = opening ? "business-opening" : "business-closing";
        var options = hours[start..end].Select(hour => new CommerceServicesMenu.Option(
            translation.Get("business-hours.hour", new { hour = hour / 100 }), () => ChooseMinute(hour))).ToList();
        if (start > 0)
            options.Add(Option("previous-page", () => OpenBusinessHourChoice(room, window, opening, back, current - 1)));
        if (end < hours.Length)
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
        && Game1.currentLocation?.ParentBuilding is Building building && FarmShop.IsShop(building)
        && FarmShop.GetInterior(building) == Game1.currentLocation
        ? Game1.currentLocation : null;

    private void OpenRestaurantMenu(GameLocation shop, string? dishId = null)
    {
        if (GetCurrentShop() != shop)
            return;

        string[] dishes = CommerceBoard.GetLearnedSeasonalDishes().ToArray();
        if (dishes.Length == 0)
        {
            ShowDetailedMenu(Text("restaurant-menu"), translation.Get("restaurant.locked"), OpenShop);
            return;
        }

        if (dishes.Length > 1 && dishId is null)
        {
            ShowMenu("restaurant-menu", OpenShop, dishes.Select(id => new CommerceServicesMenu.Option(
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
        ShowDetailedMenu(Text("restaurant-menu"), text, dishes.Length > 1 ? () => OpenRestaurantMenu(shop) : OpenShop, options.ToArray());
    }

    private void OpenMarketPrices(GameLocation location, Action back)
    {
        var cards = Game1.player.Items.OfType<Object>()
            .Concat(MarketStock.GetStockForQuotes(location))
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

        Game1.activeClickableMenu = new MarketPricesMenu(cards, translation, back);
        Game1.playSound("bigSelect");
    }

    private static string FormatPriceRange(int minimum, int maximum) => minimum == maximum ? $"{minimum}" : $"{minimum}–{maximum}";

    private void OpenMarketLedger(bool yesterday, Action back)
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
        ShowDetailedMenu(Text("market-ledger"), day.Summary, back, options.ToArray());
    }

    private string BranchName(Building building) => translation.Get("market-ledger.branch-name", new
    {
        type = FarmRestaurant.DrinkShopName(building)
            ?? Text(FarmShop.IsShop(building) ? "farm-shop" : FarmRestaurant.IsBar(building) ? "branch-bar" : "branch-restaurant"),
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

    private static void ShowDialogue(List<string> pages)
    {
        Game1.activeClickableMenu = null;
        Game1.drawObjectDialogue(pages);
    }

    private CommerceServicesMenu.Option Option(string label, Action action) => new(Text(label), action);

    private string Text(string key) => translation.Get($"services.{key}");

    private void ShowMenu(string title, Action? back, params CommerceServicesMenu.Option[] options)
        => ShowDetailedMenu(Text(title), null, back, options);

    private void ShowDetailedMenu(string title, string? description, Action? back, params CommerceServicesMenu.Option[] options)
    {
        Game1.activeClickableMenu = new CommerceServicesMenu(title, Text("back"), back, options, description);
        Game1.playSound("bigSelect");
    }
}
