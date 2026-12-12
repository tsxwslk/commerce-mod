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
    public KeybindList CommerceServices { get; set; } = new(SButton.F8);
    public bool IncludeCornucopiaInContracts { get; set; }

    internal void RegisterMenu(IModHelper helper, IManifest manifest)
    {
        helper.Events.GameLoop.GameLaunched += (_, _) =>
        {
            var api = helper.ModRegistry.GetApi<IConfigMenuApi>("spacechase0.GenericModConfigMenu");
            if (api is null)
                return;

            api.Register(manifest, () => IncludeCornucopiaInContracts = false, () => helper.WriteConfig(this));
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
        bool migrateCommerceServices = config.CommerceServicesBindingVersion == 0;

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
            if (config.CommerceServices.ToString() == nameof(SButton.Q))
                config.CommerceServices = new KeybindList(SButton.F8);

            config.CommerceServicesBindingVersion = 1;
        }

        if (migrateOverview || migrateZoom || migrateCommerceServices)
            helper.WriteConfig(config);

        return config;
    }
}

public interface IConfigMenuApi
{
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name,
        Func<string> tooltip, string fieldId);
}
