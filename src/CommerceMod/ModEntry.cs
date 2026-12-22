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
        CompanionDrone.Register(helper, ModManifest.UniqueID);
        FarmRestaurant.Register(helper);
        RestaurantKitchen.Register(ModManifest.UniqueID, helper.Translation);
        CommerceBoard.RegisterQueries();
        Jiangnan.Register(helper, ModManifest.UniqueID, config);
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
    }

    private void HandleShortcuts(MapControlsConfig config, CommerceServices services)
    {
        if (Game1.activeClickableMenu is CommerceServicesMenu { IsFarmStand: true } && config.CommerceServices.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceServices);
            Game1.activeClickableMenu.exitThisMenu();
            return;
        }

        if (!Context.CanPlayerMove || Game1.eventUp || Game1.IsChatting || Game1.globalFade)
            return;

        if (config.CommerceServices.JustPressed() && Game1.GetFarmTypeID() == CommerceFarmId)
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceServices);
            services.OpenFarmStand();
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
