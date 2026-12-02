using System;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;

namespace CommerceMod;

public sealed class ModEntry : Mod
{
    private const string CommerceFarmId = "tsxwslk.CommerceMod_Farm";
    private const string StarterStallMailId = "tsxwslk.CommerceMod_StarterStall";

    public override void Entry(IModHelper helper)
    {
        MapControlsConfig config = helper.ReadConfig<MapControlsConfig>();
        var services = new CommerceServices(helper.Translation);
        helper.Events.GameLoop.DayStarted += DeliverStarterStall;
        helper.Events.Input.ButtonsChanged += (_, _) => HandleShortcuts(config, services);
        helper.Events.Display.MenuChanged += (_, e) => (e.OldMenu as FarmOverviewMenu)?.Dispose();
    }

    private void HandleShortcuts(MapControlsConfig config, CommerceServices services)
    {
        if (Game1.activeClickableMenu is CommerceServicesMenu menu && config.CommerceServices.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceServices);
            menu.exitThisMenu();
            return;
        }

        if (Game1.activeClickableMenu is FarmOverviewMenu overview && config.FarmOverview.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.FarmOverview);
            overview.exitThisMenu();
            return;
        }

        if (!Context.CanPlayerMove || Game1.eventUp || Game1.IsChatting)
            return;

        if (config.CommerceServices.JustPressed())
        {
            Helper.Input.SuppressActiveKeybinds(config.CommerceServices);
            services.Open();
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
            Game1.activeClickableMenu = FarmOverviewMenu.Capture(Helper.Translation.Get("farm-overview.title"));
            Game1.playSound("bigSelect");
        }
        catch (Exception ex)
        {
            Monitor.Log($"Couldn't open the farm overview. {ex}", LogLevel.Warn);
            Game1.showGlobalMessage(Helper.Translation.Get("farm-overview.unavailable"));
        }
    }

    private void DeliverStarterStall(object? sender, DayStartedEventArgs e)
    {
        if (Context.IsMainPlayer
            && Game1.GetFarmTypeID() == CommerceFarmId
            && !Game1.player.hasOrWillReceiveMail(StarterStallMailId)
            && DataLoader.Mail(Game1.content).ContainsKey(StarterStallMailId))
        {
            Game1.player.mailbox.Add(StarterStallMailId);
        }
    }
}
