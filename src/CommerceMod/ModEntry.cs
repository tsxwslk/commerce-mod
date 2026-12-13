using System;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;

namespace CommerceMod;

public sealed class ModEntry : Mod
{
    internal const string CommerceFarmId = "tsxwslk.CommerceMod_Farm";
    private const string TileIndicatorsInitializedKey = "tsxwslk.CommerceMod/TileIndicatorsInitialized";

    public override void Entry(IModHelper helper)
    {
        TreeDrawPatch.Apply(ModManifest.UniqueID, Monitor);
        CropRegrowthPatch.Apply(ModManifest.UniqueID);
        MapControlsConfig config = MapControlsConfig.Load(helper);
        config.RegisterMenu(helper, ModManifest);
        FarmShop.Register(helper, ModManifest.UniqueID);
        FarmRestaurant.Register(helper);
        CommerceBoard.RegisterQueries();
        new ChestBrowser(helper).Register(ModManifest.UniqueID);
        PierreShop.Register(helper, ModManifest.UniqueID);
        PurslaneForage.Register(helper);

        var retail = new MarketRetail(helper);
        MarketLedger.Register(helper, ModManifest.UniqueID);
        new RestaurantGuests(helper, retail, ModManifest.UniqueID);
        var contracts = new ProcurementContracts(helper, config, retail.Ledger);
        var services = new CommerceServices(helper, retail, contracts);
        helper.Events.GameLoop.SaveLoaded += (_, _) => services.SyncCommissionJournal();
        helper.Events.GameLoop.DayStarted += (_, _) => services.SyncCommissionJournal();
        BouquetWorkbench.Register(ModManifest.UniqueID, helper);
        GardenProcessing.Register(helper, ModManifest.UniqueID);
        new MarketStock(helper, Monitor).Register(ModManifest.UniqueID);
        GusOrder.Register(helper, ModManifest.UniqueID, retail.Ledger);
        helper.Events.Player.InventoryChanged += (_, e) =>
        {
            if (e.IsLocalPlayer && Context.IsWorldReady && MarketStock.IsCommerceFarmHost())
                services.Board.RefreshProgress();
        };
        helper.Events.GameLoop.SaveLoaded += (_, _) => FarmhouseLayout.UpdateExistingSave(Monitor);
        helper.Events.GameLoop.DayStarted += (_, _) => FarmhouseLayout.FurnishStarterHouse();
        helper.Events.GameLoop.DayStarted += InitializeTileIndicators;
        helper.Events.Input.ButtonsChanged += (_, _) => HandleShortcuts(config, services);
        helper.Events.Display.RenderedWorld += (_, e) => services.Board.DrawAvailableMarker(e.SpriteBatch);
        helper.Events.Display.MenuChanged += (_, e) => (e.OldMenu as FarmOverviewMenu)?.Dispose();
    }

    private void HandleShortcuts(MapControlsConfig config, CommerceServices services)
    {
        if (Game1.activeClickableMenu is CommerceBoardMenu && config.CommerceBoard.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceBoard);
            Game1.activeClickableMenu.exitThisMenu();
            return;
        }

        if (Game1.activeClickableMenu is (CommerceServicesMenu or CommerceBoardMenu or MarketPricesMenu or RestaurantDishesMenu)
            && config.CommerceServices.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceServices);
            Game1.activeClickableMenu.exitThisMenu();
            return;
        }

        if (Game1.activeClickableMenu is FarmOverviewMenu overview && config.FarmOverview.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.FarmOverview);
            overview.exitThisMenu();
            return;
        }

        if (!Context.CanPlayerMove || Game1.eventUp || Game1.IsChatting || Game1.globalFade)
            return;

        if (config.CommerceBoard.JustPressed() && MarketStock.IsCommerceFarmHost())
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceBoard);
            services.Board.Open();
        }
        else if (config.CommerceServices.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceServices);
            services.OpenFromShortcut();
        }
        else if (config.FarmOverview.JustPressed() && Game1.currentLocation is Farm && Game1.GetFarmTypeID() == CommerceFarmId)
        {
            Helper.Input.SuppressActiveKeybinds(config.FarmOverview);
            OpenFarmOverview();
        }
        else if (config.ZoomIn.JustPressed())
        {
            ChangeZoom(config.ZoomIn, 5);
        }
        else if (config.ZoomOut.JustPressed())
        {
            ChangeZoom(config.ZoomOut, -5);
        }
    }

    private void ChangeZoom(KeybindList binding, int step)
    {
        Helper.Input.SuppressActiveKeybinds(binding);
        int current = (int)Math.Round(Game1.options.desiredBaseZoomLevel * 100);
        int next = Math.Clamp(current + step, 50, 125);
        Game1.options.desiredBaseZoomLevel = next / 100f;
        Game1.options.optionsDirty = true;
        Game1.showGlobalMessage(Helper.Translation.Get("zoom-level", new { percent = next }));
    }

    private void OpenFarmOverview()
    {
        try
        {
            Game1.activeClickableMenu = FarmOverviewMenu.Capture(
                Helper.Translation.Get("farm-overview.title"),
                Helper.Translation.Get("farm-overview.invalid-destination"));
            Game1.playSound("bigSelect");
        }
        catch (Exception ex)
        {
            Monitor.Log($"Couldn't open the farm overview. {ex}", LogLevel.Warn);
            Game1.showGlobalMessage(Helper.Translation.Get("farm-overview.unavailable"));
        }
    }

    private void InitializeTileIndicators(object? sender, DayStartedEventArgs e)
    {
        if (Game1.GetFarmTypeID() != CommerceFarmId || Game1.player.modData.ContainsKey(TileIndicatorsInitializedKey))
            return;

        Game1.options.alwaysShowToolHitLocation = true;
        Game1.options.hideToolHitLocationWhenInMotion = false;
        Game1.options.showPlacementTileForGamepad = true;
        Game1.options.optionsDirty = true;
        Game1.player.modData[TileIndicatorsInitializedKey] = "1";
    }
}
