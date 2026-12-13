using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class MarketStock
{
    private const string StarterKitMailId = "tsxwslk.CommerceMod_StarterMarketKit";
    private const string OldStallMailId = "tsxwslk.CommerceMod_StarterStall";
    private const string MarketEndTableId = "(F)tsxwslk.CommerceMod_MarketEndTable";
    private const string MarketStallId = "(F)tsxwslk.CommerceMod_MarketStall";
    private const string PendingItemKey = "tsxwslk.CommerceMod/PendingRestock";

    private readonly IModHelper helper;
    private readonly IMonitor monitor;

    internal MarketStock(IModHelper helper, IMonitor monitor)
    {
        this.helper = helper;
        this.monitor = monitor;
    }

    internal void Register(string modId)
    {
        helper.Events.GameLoop.DayStarted += (_, _) => DeliverStarterKit();
        helper.Events.GameLoop.SaveLoaded += (_, _) => RefreshMarketTableSprites();
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) =>
        {
            if (!IsCommerceFarmHost())
                return;
            Farm farm = Game1.getFarm();
            RefillTables(farm);
            foreach (var building in FarmShop.GetBuildings(farm))
            {
                if (FarmShop.GetInterior(building) is GameLocation shop)
                    RefillTables(shop);
            }
        };
        helper.ConsoleCommands.Add("commerce_test_sale", "Simulate a sale at the table you face, or supply integer tile coordinates. Usage: commerce_test_sale [tile-x tile-y]",
            SimulateSale);

        new Harmony(modId).Patch(
            AccessTools.Method(typeof(Furniture), nameof(Furniture.performObjectDropInAction)),
            postfix: new HarmonyMethod(typeof(MarketStock), nameof(OnItemPlaced)));
    }

    internal static bool IsCommerceFarmHost() =>
        Context.IsWorldReady && Context.IsMainPlayer && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId;

    private static void DeliverStarterKit()
    {
        if (!IsCommerceFarmHost() || Game1.player.hasOrWillReceiveMail(StarterKitMailId)
            || !DataLoader.Mail(Game1.content).ContainsKey(StarterKitMailId))
            return;

        Game1.player.mailbox.Remove(OldStallMailId);
        Game1.player.mailbox.Add(StarterKitMailId);
    }

    private static void RefreshMarketTableSprites()
    {
        if (!IsCommerceFarmHost())
            return;

        var data = ItemRegistry.GetDataOrErrorItem(MarketEndTableId);
        if (data.IsErrorItem)
            return;

        Rectangle sprite = data.GetSourceRect();
        // Furniture keeps its source rectangle in the save, including pieces stored in chests.
        Utility.ForEachItem(item =>
        {
            if (item is Furniture table && table.QualifiedItemId == MarketEndTableId && table.defaultSourceRect.Value != sprite)
                table.InitializeAtTile(table.TileLocation);
            return true;
        });
    }

    // A manual placement fills the table even when it was waiting for stock of a different item.
    private static void OnItemPlaced(Furniture __instance, bool probe)
    {
        if (!probe && __instance.heldObject.Value is not null)
            __instance.modData.Remove(PendingItemKey);
    }

    // Buyers take the displayed item. Only a sale puts an empty table in the refill queue.
    internal static Object? TakeForSale(GameLocation location, Furniture table)
    {
        Object? display = table.heldObject.Value;
        if (!IsCommerceFarmHost() || !location.furniture.Contains(table) || !table.IsTable() || !CanSell(display))
            return null;

        table.SetHeldObject(null);
        display!.performRemoveAction();
        table.modData[PendingItemKey] = GardenProcessing.MarketId(display);
        return display;
    }

    internal static bool IsMarketFurniture(Furniture table) => table.QualifiedItemId is MarketEndTableId or MarketStallId;

    internal static Furniture? FindMenuTable(GameLocation location, string itemId) =>
        location.furniture.FirstOrDefault(table => table.IsTable()
            && (table.heldObject.Value?.QualifiedItemId == itemId
                || (table.heldObject.Value is null && table.modData.GetValueOrDefault(PendingItemKey) == itemId)));

    internal static bool TryListMenuDish(GameLocation location, string itemId, Farmer player)
    {
        if (FindMenuTable(location, itemId) is not null
            || player.Items.OfType<Object>().FirstOrDefault(item => item.QualifiedItemId == itemId) is not Object dish)
            return false;

        foreach (Furniture table in location.furniture.Where(table => table.IsTable() && table.heldObject.Value is null
            && !table.modData.ContainsKey(PendingItemKey)).OrderByDescending(table => GetSupplyChests(location, table).Any()))
        {
            if (!table.performObjectDropInAction(dish, probe: false, who: null))
                continue;

            player.Items.Reduce(dish, 1);
            return true;
        }
        return false;
    }

    internal static bool TryRemoveMenuDish(GameLocation location, Furniture table, string itemId, Farmer player)
    {
        if (!location.furniture.Contains(table) || !table.IsTable())
            return false;

        if (table.heldObject.Value is Object dish && dish.QualifiedItemId == itemId)
        {
            if (!player.couldInventoryAcceptThisItem(dish) || !player.addItemToInventoryBool(dish.getOne()))
                return false;
            table.SetHeldObject(null);
            dish.performRemoveAction();
        }
        else if (table.heldObject.Value is not null || table.modData.GetValueOrDefault(PendingItemKey) != itemId)
            return false;

        table.modData.Remove(PendingItemKey);
        return true;
    }

    internal static int CountAvailable(GameLocation location, Furniture table, Object display, int maximum, int unitPrice)
    {
        int quantity = 1;
        foreach (Object stock in GetMatchingStock(location, table, display, unitPrice))
        {
            quantity += Math.Min(maximum - quantity, stock.Stack);
            if (quantity == maximum)
                break;
        }
        return quantity;
    }

    internal static IEnumerable<Object> GetMatchingStock(GameLocation location, Furniture table, Object display, int unitPrice)
    {
        foreach (Chest chest in GetSaleChests(location, table))
        {
            foreach (Item item in chest.GetItemsForPlayer())
            {
                if (item is Object stock && IsMatchingStock(stock, display, unitPrice))
                    yield return stock;
            }
        }
    }

    internal static int Buy(GameLocation location, Furniture table, Object display, int maximum)
    {
        if (maximum <= 0 || !ReferenceEquals(table.heldObject.Value, display) || TakeForSale(location, table) is null)
            return 0;

        int quantity = 1;
        int unitPrice = MarketPrice.GetSalePrice(display);
        foreach (Chest chest in GetSaleChests(location, table))
        {
            if (quantity == maximum)
                break;

            var items = chest.GetItemsForPlayer();
            for (int slot = items.Count - 1; slot >= 0 && quantity < maximum; slot--)
            {
                if (items[slot] is not Object stock || !IsMatchingStock(stock, display, unitPrice))
                    continue;

                int count = Math.Min(maximum - quantity, stock.Stack);
                if (count == stock.Stack)
                    items.RemoveAt(slot);
                else
                    stock.Stack -= count;
                quantity += count;
            }
        }
        return quantity;
    }

    // As with restocking, an open chest already has a mutex owner.
    private static IEnumerable<Chest> GetSaleChests(GameLocation location, Furniture table) =>
        GetSupplyChests(location, table).Where(chest => !chest.GetMutex().IsLocked());

    private static bool IsMatchingStock(Object stock, Object display, int unitPrice) =>
        GardenProcessing.MarketId(stock) == GardenProcessing.MarketId(display) && stock.Quality == display.Quality
        && stock.Stack > 0 && GetPrice(stock) > 0 && MarketPrice.GetSalePrice(stock) == unitPrice;

    internal static bool CanSell(Object? item) => item is { Stack: 1 } && !item.bigCraftable.Value && GetPrice(item) > 0;

    internal static bool CanDisplay(Object item) => !item.bigCraftable.Value && item is not Wallpaper
        && (item is not Furniture furniture || (furniture.getTilesWide() == 1 && furniture.getTilesHigh() == 1))
        && GetPrice(item) > 0;

    internal static int GetPrice(Object item) => item is Furniture ? item.salePrice() : item.sellToStorePrice();

    private static void RefillTables(GameLocation location)
    {
        foreach (Furniture table in location.furniture)
        {
            if (!table.modData.TryGetValue(PendingItemKey, out string? itemId))
                continue;

            if (table.heldObject.Value is not null)
            {
                table.modData.Remove(PendingItemKey);
                continue;
            }

            foreach (Chest chest in GetSupplyChests(location, table))
            {
                if (TryRefill(table, chest, itemId))
                    break;
            }
        }
    }

    private static IEnumerable<Chest> GetSupplyChests(GameLocation location, Furniture table) =>
        AdjacentChests(location, new Rectangle(table.TileLocation.ToPoint(), new Point(table.getTilesWide(), table.getTilesHigh())));

    internal static IEnumerable<Chest> AdjacentChests(GameLocation location, Rectangle bounds)
    {
        for (int y = bounds.Top - 1; y <= bounds.Bottom; y++)
        {
            for (int x = bounds.Left - 1; x <= bounds.Right; x++)
            {
                if (!bounds.Contains(x, y)
                    && location.objects.TryGetValue(new Vector2(x, y), out Object? obj)
                    && obj is Chest { SpecialChestType: Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest } chest
                    && chest.playerChest.Value && !chest.giftbox.Value && chest.GlobalInventoryId is null)
                    yield return chest;
            }
        }
    }

    internal static IEnumerable<Object> GetStockForQuotes(GameLocation location, bool openStandsOnly = false)
    {
        var chests = new HashSet<Chest>();
        foreach (Furniture table in location.furniture)
        {
            if (!table.IsTable() || (openStandsOnly && location is Farm && !MarketRetail.IsOpen(table)))
                continue;

            if (table.heldObject.Value is Object display)
                yield return display;

            foreach (Chest chest in GetSupplyChests(location, table))
            {
                if (!chests.Add(chest))
                    continue;

                foreach (Item item in chest.GetItemsForPlayer())
                {
                    if (item is Object stock)
                        yield return stock;
                }
            }
        }
    }

    private static bool TryRefill(Furniture table, Chest chest, string itemId)
    {
        // The host edits the inventory on the game thread. An open chest already has a mutex owner.
        if (chest.GetMutex().IsLocked())
            return false;

        var items = chest.GetItemsForPlayer();
        for (int slot = 0; slot < items.Count; slot++)
        {
            if (items[slot] is not Object stock || stock.Stack <= 0
                || (stock.QualifiedItemId != itemId && GardenProcessing.MarketId(stock) != itemId)
                || GetPrice(stock) <= 0 || !table.performObjectDropInAction(stock, probe: false, who: null))
                continue;

            if (stock.Stack == 1)
                items.RemoveAt(slot);
            else
                stock.Stack--;

            table.modData.Remove(PendingItemKey);
            return true;
        }
        return false;
    }

    private void SimulateSale(string command, string[] args)
    {
        if (!IsCommerceFarmHost() || Game1.currentLocation is not Farm farm)
        {
            monitor.Log(helper.Translation.Get("market-test.farm-required"), LogLevel.Info);
            return;
        }

        Vector2 tile;
        if (args.Length == 0)
            tile = Utility.getTranslatedVector2(Game1.player.Tile, Game1.player.FacingDirection, 1f);
        else if (args.Length == 2 && int.TryParse(args[0], out int x) && int.TryParse(args[1], out int y))
            tile = new Vector2(x, y);
        else
        {
            monitor.Log(helper.Translation.Get("market-test.tile-coordinates"), LogLevel.Info);
            return;
        }

        Object? sold = farm.GetFurnitureAt(tile) is Furniture table ? TakeForSale(farm, table) : null;
        monitor.Log(sold is not null
            ? helper.Translation.Get("market-test.sold", new { item = sold.DisplayName, x = (int)tile.X, y = (int)tile.Y })
            : helper.Translation.Get("market-test.empty", new { x = (int)tile.X, y = (int)tile.Y }), LogLevel.Info);
    }
}
