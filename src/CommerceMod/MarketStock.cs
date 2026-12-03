using System;
using System.Collections.Generic;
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
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) =>
        {
            if (IsCommerceFarmHost())
                RefillTables(Game1.getFarm());
        };
        helper.ConsoleCommands.Add("commerce_test_sale", "Simulate a sale to test restocking. Usage: commerce_test_sale <tile-x> <tile-y>",
            SimulateSale);

        new Harmony(modId).Patch(
            AccessTools.Method(typeof(Furniture), nameof(Furniture.performObjectDropInAction)),
            postfix: new HarmonyMethod(typeof(MarketStock), nameof(OnItemPlaced)));
    }

    private static bool IsCommerceFarmHost() =>
        Context.IsWorldReady && Context.IsMainPlayer && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId;

    private static void DeliverStarterKit()
    {
        if (!IsCommerceFarmHost() || Game1.player.hasOrWillReceiveMail(StarterKitMailId)
            || !DataLoader.Mail(Game1.content).ContainsKey(StarterKitMailId))
            return;

        Game1.player.mailbox.Remove(OldStallMailId);
        Game1.player.mailbox.Add(StarterKitMailId);
    }

    // A manual placement fills the table even when it was waiting for stock of a different item.
    private static void OnItemPlaced(Furniture __instance, bool probe)
    {
        if (!probe && __instance.heldObject.Value is not null)
            __instance.modData.Remove(PendingItemKey);
    }

    // Buyers take the displayed item. Only a sale puts an empty table in the refill queue.
    internal static Object? TakeForSale(Farm farm, Furniture table)
    {
        Object? display = table.heldObject.Value;
        if (!IsCommerceFarmHost() || !farm.furniture.Contains(table) || !table.IsTable() || display is null
            || display.Stack != 1 || GetPrice(display) <= 0)
            return null;

        table.SetHeldObject(null);
        display.performRemoveAction();
        table.modData[PendingItemKey] = display.QualifiedItemId;
        return display;
    }

    private static int GetPrice(Object item) => item is Furniture ? item.salePrice() : item.sellToStorePrice();

    private static void RefillTables(Farm farm)
    {
        foreach (Furniture table in farm.furniture)
        {
            if (!table.modData.TryGetValue(PendingItemKey, out string? itemId))
                continue;

            if (table.heldObject.Value is not null)
            {
                table.modData.Remove(PendingItemKey);
                continue;
            }

            foreach (Chest chest in GetSupplyChests(farm, table))
            {
                if (TryRefill(table, chest, itemId))
                    break;
            }
        }
    }

    private static IEnumerable<Chest> GetSupplyChests(Farm farm, Furniture table)
    {
        var bounds = new Rectangle(table.TileLocation.ToPoint(), new Point(table.getTilesWide(), table.getTilesHigh()));
        for (int y = bounds.Top - 1; y <= bounds.Bottom; y++)
        {
            for (int x = bounds.Left - 1; x <= bounds.Right; x++)
            {
                if (!bounds.Contains(x, y)
                    && farm.objects.TryGetValue(new Vector2(x, y), out Object? obj)
                    && obj is Chest { SpecialChestType: Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest } chest
                    && chest.playerChest.Value && !chest.giftbox.Value && chest.GlobalInventoryId is null)
                    yield return chest;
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
            if (items[slot] is not Object stock || stock.QualifiedItemId != itemId || stock.Stack <= 0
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
        if (!IsCommerceFarmHost() || Game1.currentLocation is not Farm farm
            || args.Length != 2 || !int.TryParse(args[0], out int x) || !int.TryParse(args[1], out int y))
        {
            monitor.Log("On Commerce Farm as the host, use commerce_test_sale <tile-x> <tile-y>.", LogLevel.Info);
            return;
        }

        Object? sold = farm.GetFurnitureAt(new Vector2(x, y)) is Furniture table ? TakeForSale(farm, table) : null;
        monitor.Log(sold is not null ? $"Simulated a sale of {sold.DisplayName} without payment."
            : "No sellable item on that table.", LogLevel.Info);
    }
}
