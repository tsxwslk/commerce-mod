using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework.Content;
using StardewValley;
using StardewValley.GameData.Characters;
using StardewValley.Locations;

namespace CommerceMod;

internal static class RetailVillagers
{
    internal const int FirstArrival = 1000;
    private static bool IsJellyDay => Game1.season == Season.Summer && Game1.dayOfMonth == 28;
    internal static bool IsRetailDay => IsJellyDay || MarketShopping.IsShoppingDay();
    internal static int LastArrival => IsJellyDay ? 1730 : 2200;
    private const int ReturnBuffer = 10;
    private const int MinimumVisit = 30;
    private const int MaximumVisit = 120;
    // Data/Characters keys whose vanilla sheets lack a complete four-direction walk cycle.
    private static readonly HashSet<string> ResidentsWithoutWalkingSprites = new(StringComparer.Ordinal)
    {
        "Bouncer",
        "Gil",
        "Gunther",
        "Henchman",
        "Marlon",
        "Mister Qi",
        "Mr. Qi",
        "Old Mariner"
    };
    private static readonly Lazy<string[]> VanillaResidents = new(ReadResidents);

    internal static IEnumerable<NPC> Residents()
    {
        foreach (string name in VanillaResidents.Value)
        {
            if (Game1.getCharacterFromName(name) is { IsVillager: true, SimpleNonVillagerNPC: false } npc)
                yield return npc;
        }
    }

    private static string[] ReadResidents()
    {
        using var content = new ContentManager(Game1.content.ServiceProvider, Game1.content.RootDirectory);
        return content.Load<Dictionary<string, CharacterData>>("Data/Characters")
            .Where(entry => entry.Value.Home is { Count: > 0 } && !ResidentsWithoutWalkingSprites.Contains(entry.Key))
            .Select(entry => entry.Key).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    internal static int? GetDeadline(NPC npc, Farm farm, int time)
    {
        if (npc.currentLocation is not GameLocation location
            || (location.GetParentLocation() == farm && location is not FarmHouse)
            || npc.IsInvisible || npc.isSleeping.Value || npc.isMoving() || npc.IsWalkingTowardPlayer
            || npc.controller is not null || npc.temporaryController is not null || npc.queuedSchedulePaths.Count > 0
            || npc.currentScheduleDelay > 0 || npc.IsReturningToEndPoint() || npc.IsWalkingInSquare
            || npc.doingEndOfRouteAnimation.Value || npc.goingToDoEndOfRouteAnimation.Value
            || npc.shouldPlayRobinHammerAnimation.Value || npc.shouldPlaySpousePatioAnimation.Value)
            return null;

        (int starts, int ends) = WorkHours(npc.Name, location.Name);
        bool spouseAtHome = location is FarmHouse && npc.isMarried();
        if ((npc.ignoreScheduleToday && !spouseAtHome) || (time >= starts && time < ends))
            return null;

        int now = Utility.ConvertTimeToMinutes(time);
        int next = (npc.ignoreScheduleToday ? null : npc.Schedule)?.Keys.Where(value => value > time)
            .Select(Utility.ConvertTimeToMinutes).DefaultIfEmpty(int.MaxValue).Min() ?? int.MaxValue;
        if (spouseAtHome)
            next = Math.Min(next, Utility.ConvertTimeToMinutes(2130));
        if (time < starts)
            next = Math.Min(next, Utility.ConvertTimeToMinutes(starts));
        int deadline = Math.Min(now + MaximumVisit, Math.Min(next - ReturnBuffer, IsJellyDay ? 18 * 60 : 23 * 60));
        return deadline - now >= MinimumVisit ? deadline : null;
    }

    internal static bool CanVisitToday(NPC npc, Farm farm)
    {
        if (npc.currentLocation is not GameLocation location || npc.IsInvisible)
            return false;

        int start = Math.Max(FirstArrival, Game1.timeOfDay);
        if (start > LastArrival)
            return false;
        if (GetDeadline(npc, farm, start) is not null)
            return true;
        if (npc.ignoreScheduleToday)
            return false;

        // Forecast using schedule gaps. The live check still decides whether the resident can leave.
        int last = Utility.ConvertTimeToMinutes(start);
        foreach (int time in (npc.Schedule?.Keys ?? Enumerable.Empty<int>()).Where(time => time >= start).OrderBy(time => time))
        {
            if (last > Utility.ConvertTimeToMinutes(LastArrival))
                return false;
            int next = Utility.ConvertTimeToMinutes(time);
            if (next - last >= MinimumVisit + ReturnBuffer)
                return true;
            last = next;
        }
        (int starts, int ends) = WorkHours(npc.Name, location.Name);
        return last <= Utility.ConvertTimeToMinutes(LastArrival)
            && (!(LastArrival >= starts && LastArrival < ends) || npc.Schedule?.Keys.Any(time => time >= start && time <= LastArrival) == true);
    }

    // Several shop shifts use a single stationary schedule entry or have no route at all.
    private static (int Starts, int Ends) WorkHours(string name, string location) => (name, location) switch
    {
        ("Pierre", "SeedShop") or ("Willy", "FishShop") or ("Robin", "ScienceHouse")
            or ("Marnie", "AnimalShop") => (900, 1700),
        ("Gus", "Saloon") => (1200, 2400),
        ("Emily", "Saloon") => (1600, 2400),
        ("Clint", "Blacksmith") => (900, 1600),
        ("Harvey" or "Maru", "Hospital") => (900, 1500),
        ("Sandy", "SandyHouse") => (900, 2000),
        ("Morris", "JojaMart") => (900, 2100),
        ("Pam", "BusStop") when Game1.MasterPlayer.mailReceived.Contains("ccVault") => (1000, 1700),
        _ => (0, 0)
    };
}
