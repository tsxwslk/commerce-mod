using StardewModdingAPI;
using StardewModdingAPI.Utilities;

namespace CommerceMod;

internal sealed class MapControlsConfig
{
    public int FarmOverviewBindingVersion { get; set; }
    public KeybindList ZoomIn { get; set; } = KeybindList.Parse("OemPlus, Add");
    public KeybindList ZoomOut { get; set; } = KeybindList.Parse("OemMinus, Subtract");
    public KeybindList FarmOverview { get; set; } = new(SButton.V);
    public KeybindList CommerceServices { get; set; } = new(SButton.Q);
}
