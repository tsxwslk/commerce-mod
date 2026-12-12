using System;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace CommerceMod;

internal sealed class MapControlsConfig
{
    public int FarmOverviewBindingVersion { get; set; }
    public int ZoomBindingVersion { get; set; }
    public int CommerceServicesBindingVersion { get; set; }
    public KeybindList ZoomIn { get; set; } = new(SButton.OemPeriod);
    public KeybindList ZoomOut { get; set; } = new(SButton.OemComma);
    public KeybindList FarmOverview { get; set; } = new(SButton.V);
    public KeybindList CommerceServices { get; set; } = new(SButton.H);
    public KeybindList CommerceBoard { get; set; } = new(SButton.G);
    public bool IncludeCornucopiaInContracts { get; set; }

    internal void RegisterMenu(IModHelper helper, IManifest manifest)
    {
        helper.Events.GameLoop.GameLaunched += (_, _) =>
        {
            var api = helper.ModRegistry.GetApi<IConfigMenuApi>("spacechase0.GenericModConfigMenu");
            if (api is null)
                return;

            api.Register(manifest, () =>
            {
                CommerceServices = new KeybindList(SButton.H);
                CommerceBoard = new KeybindList(SButton.G);
                IncludeCornucopiaInContracts = false;
            }, () => helper.WriteConfig(this));
            api.AddKeybindList(manifest, () => CommerceServices, value => CommerceServices = value,
                () => helper.Translation.Get("services.title"), null, nameof(CommerceServices));
            api.AddKeybindList(manifest, () => CommerceBoard, value => CommerceBoard = value,
                () => helper.Translation.Get("services.commerce-board"), null, nameof(CommerceBoard));
            api.AddBoolOption(manifest, () => IncludeCornucopiaInContracts, value => IncludeCornucopiaInContracts = value,
                () => helper.Translation.Get("contracts.config-cornucopia"),
                () => helper.Translation.Get("contracts.config-cornucopia-tooltip"), nameof(IncludeCornucopiaInContracts));
        };
    }

    internal static MapControlsConfig Load(IModHelper helper)
    {
        MapControlsConfig config = helper.ReadConfig<MapControlsConfig>();
        bool migrateOverview = config.FarmOverviewBindingVersion == 0;
        bool migrateZoom = config.ZoomBindingVersion == 0;
        bool migrateCommerceServices = config.CommerceServicesBindingVersion < 2;

        if (migrateOverview)
        {
            if (config.FarmOverview.ToString() == nameof(SButton.F8))
                config.FarmOverview = new KeybindList(SButton.V);

            config.FarmOverviewBindingVersion = 1;
        }

        if (migrateZoom)
        {
            if (config.ZoomIn.ToString() == "OemPlus, Add")
                config.ZoomIn = new KeybindList(SButton.OemPeriod);
            if (config.ZoomOut.ToString() == "OemMinus, Subtract")
                config.ZoomOut = new KeybindList(SButton.OemComma);

            config.ZoomBindingVersion = 1;
        }

        if (migrateCommerceServices)
        {
            string binding = config.CommerceServices.ToString();
            if (binding == nameof(SButton.F8) || (config.CommerceServicesBindingVersion == 0 && binding == nameof(SButton.Q)))
                config.CommerceServices = new KeybindList(SButton.H);

            config.CommerceServicesBindingVersion = 2;
        }

        if (migrateOverview || migrateZoom || migrateCommerceServices)
            helper.WriteConfig(config);

        return config;
    }
}

public interface IConfigMenuApi
{
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    void AddKeybindList(IManifest mod, Func<KeybindList> getValue, Action<KeybindList> setValue, Func<string> name,
        Func<string>? tooltip, string fieldId);
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name,
        Func<string> tooltip, string fieldId);
}
