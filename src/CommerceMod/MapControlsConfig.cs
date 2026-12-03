using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace CommerceMod;

internal sealed class MapControlsConfig
{
    public int FarmOverviewBindingVersion { get; set; }
    public int ZoomBindingVersion { get; set; }
    public KeybindList ZoomIn { get; set; } = new(SButton.OemPeriod);
    public KeybindList ZoomOut { get; set; } = new(SButton.OemComma);
    public KeybindList FarmOverview { get; set; } = new(SButton.V);
    public KeybindList CommerceServices { get; set; } = new(SButton.Q);

    internal static MapControlsConfig Load(IModHelper helper)
    {
        MapControlsConfig config = helper.ReadConfig<MapControlsConfig>();
        bool migrateOverview = config.FarmOverviewBindingVersion == 0;
        bool migrateZoom = config.ZoomBindingVersion == 0;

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

        if (migrateOverview || migrateZoom)
            helper.WriteConfig(config);

        return config;
    }
}
