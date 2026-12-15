using System;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace CommerceMod;

internal sealed class MapControlsConfig
{
    public int ZoomBindingVersion { get; set; }
    public int CommerceServicesBindingVersion { get; set; }
    public KeybindList ZoomIn { get; set; } = new(SButton.OemPeriod);
    public KeybindList ZoomOut { get; set; } = new(SButton.OemComma);
    public KeybindList CommerceServices { get; set; } = new(SButton.H);
    public bool EnableCompactMillStarch { get; set; }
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
                IncludeCornucopiaInContracts = false;
                EnableCompactMillStarch = false;
            }, () => helper.WriteConfig(this));
            if (helper.ModRegistry.IsLoaded("Cornucopia.ArtisanMachines"))
                api.AddBoolOption(manifest, () => EnableCompactMillStarch, value => EnableCompactMillStarch = value,
                    () => helper.Translation.Get("jiangnan.mill"), () => helper.Translation.Get("jiangnan.mill-hint"), nameof(EnableCompactMillStarch));
            api.AddKeybindList(manifest, () => CommerceServices, value => CommerceServices = value,
                () => helper.Translation.Get("services.market-retail"), null, nameof(CommerceServices));
            api.AddBoolOption(manifest, () => IncludeCornucopiaInContracts, value => IncludeCornucopiaInContracts = value,
                () => helper.Translation.Get("contracts.config-cornucopia"),
                () => helper.Translation.Get("contracts.config-cornucopia-tooltip"), nameof(IncludeCornucopiaInContracts));
        };
    }

    internal static MapControlsConfig Load(IModHelper helper)
    {
        MapControlsConfig config = helper.ReadConfig<MapControlsConfig>();
        bool migrateZoom = config.ZoomBindingVersion == 0;
        bool migrateCommerceServices = config.CommerceServicesBindingVersion < 3;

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
            if ((config.CommerceServicesBindingVersion < 2 && binding == nameof(SButton.F8))
                || (config.CommerceServicesBindingVersion == 0 && binding == nameof(SButton.Q)))
                config.CommerceServices = new KeybindList(SButton.H);

            // Rewrite old configs without the retired overview and quest board bindings.
            config.CommerceServicesBindingVersion = 3;
        }

        if (migrateZoom || migrateCommerceServices)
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
