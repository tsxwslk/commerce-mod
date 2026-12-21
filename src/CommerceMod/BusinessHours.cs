using System;
using System.Globalization;
using StardewValley;

namespace CommerceMod;

internal static class BusinessHours
{
    internal const int Earliest = 600;
    internal const int Latest = 2600;
    internal const int DrinkShopOpening = 900;
    private const string HoursKey = "tsxwslk.CommerceMod/BusinessHours";
    private const string AutomaticKey = "tsxwslk.CommerceMod/AutomaticHours";

    internal readonly record struct Window(int Opening, int Closing)
    {
        internal bool Contains(int time) => time >= Opening && time < Closing;
    }

    internal static Window GetWindow(GameLocation room)
    {
        if (room.modData.TryGetValue(HoursKey, out string? saved))
        {
            string[] times = saved.Split('-');
            if (times.Length == 2 && int.TryParse(times[0], out int opening) && int.TryParse(times[1], out int closing)
                && IsValidTime(opening) && IsValidTime(closing) && opening < closing)
                return new Window(opening, closing);
        }

        return FarmRestaurant.IsBar(room.ParentBuilding) ? new Window(DrinkShopOpening, 2200)
            : FarmRestaurant.IsDiningBuilding(room.ParentBuilding) ? new Window(1200, 2100)
            : new Window(1000, 2200);
    }

    private static bool IsValidTime(int time) => time is >= Earliest and <= Latest && time % 100 < 60 && time % 10 == 0;

    internal static bool IsAutomatic(GameLocation room) => room.modData.GetValueOrDefault(AutomaticKey) == "1";

    internal static bool IsOpen(GameLocation room, bool manuallyOpen) =>
        IsAutomatic(room) ? GetWindow(room).Contains(Game1.timeOfDay) : manuallyOpen;

    internal static void SetAutomatic(GameLocation room, bool enabled)
    {
        if (enabled)
            room.modData[AutomaticKey] = "1";
        else
            room.modData.Remove(AutomaticKey);
    }

    internal static void SaveWindow(GameLocation room, Window window)
    {
        room.modData[HoursKey] = FormattableString.Invariant($"{window.Opening}-{window.Closing}");
        SetAutomatic(room, true);
    }

    internal static string FormatTime(int time) => string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", time / 100, time % 100);
}
