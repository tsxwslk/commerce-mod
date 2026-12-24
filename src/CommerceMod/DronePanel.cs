using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using Option = CommerceMod.CommerceServicesMenu.Option;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private static readonly string[] Pages = { "overview", Guard, Wood, Mine, "farm", "battery" };
    private static readonly int[] Radii = { 5, 10, 15, 20, 25, 30 };
    private static readonly int[] Sizes = { 3, 5, 7, 9, 11, 15, 21 };
    private static readonly int[] Reserves = { 0, 250, 500, 1000, 2000 };
    private static readonly int[] Modes = { 0, 1, 2 };
    private static readonly int[] today = new int[7];
    private enum Job { Guard, Wood, Mine, Hoe, Water, Harvest, Mow }

    // Only these settings default to on. In particular an old 'wood=1' does NOT opt into farm cleanup.
    private static readonly HashSet<string> Defaults = new()
    {
        Wood, Mine, Guard, "laser", "emp", "shield", "magnet", "overnight", "wild", "oak", "maple", "pine",
        "mature", "stump", "twig", "bigStump", "log", "mines", "skull", "quarry", "volcano", "rock", "boulder",
        "mineRock", "lavaRock", "copper", "iron", "gold", "iridium", "radioactive", "gem", "geode", "otherOre",
        "hoe", "water", "scythe", "weeds", "caveGrass", "single", "regrow", "fruit", "bees", "sounds"
    };

    private static bool Enabled(Building h, string key) => h.modData.GetValueOrDefault(Prefix + key) switch
    {
        "1" => true, "0" => false, _ => Defaults.Contains(key)
    };

    private static int Setting(Building h, string key, int[] allowed, int fallback) =>
        int.TryParse(h.modData.GetValueOrDefault(Prefix + key), out int value) && Array.IndexOf(allowed, value) >= 0 ? value : fallback;
    private static int Radius(Building h, string key) => Setting(h, key + "Range", Radii, 20);
    private static int Reserve(Building h) => Setting(h, "hold", Reserves, 500);
    private static int Available(Building h) => Energy(h) - Reserve(h);
    private static int HoeSize(Building h) => Setting(h, "size", Sizes, 5);

    internal static void Open(Building h, bool atHangar) => Panel(h, atHangar, 0);

    private static void Panel(Building h, bool atHangar, int tab, string? group = null)
    {
        if (Hangar != h || h.GetBuildingChest("Gems") is not Chest chest)
            return;
        void Back() => Panel(h, atHangar, tab);
        var tabs = Pages.Select((key, i) => new Option(T(key), () => Panel(h, atHangar, i))).ToArray();
        var rows = new List<Option>();
        void Save(string key, int value)
        {
            if (Hangar != h) return;
            h.modData[Prefix + key] = value.ToString();
            if (key == "sounds" && value == 1) Sound(h, MowCue);
            else Game1.playSound("smallSelect");
            Panel(h, atHangar, tab, group);
        }
        void Toggles(params string[] keys)
        {
            foreach (string key in keys)
            {
                bool available = key != "shield" || shieldAvailable;
                bool on = available && Enabled(h, key);
                rows.Add(new(T(key), () => Save(key, on ? 0 : 1), on ? new Color(197, 234, 170) : Color.White,
                    Completed: on, Enabled: available, Subtitle: T(!available ? "unavailable" : on ? "on" : "off")));
            }
        }
        void Cycle(string key, int[] choices, int current, string display) => rows.Add(new(T(key) + "  >",
            () => Save(key, choices[(Array.IndexOf(choices, current) + 1) % choices.Length]), Subtitle: display));
        void Range(string key) => Cycle(key + "Range", Radii, Radius(h, key), T("tiles", new { n = Radius(h, key) }));
        void Groups(params string[] names)
        {
            foreach (string name in names)
                rows.Add(new(T(name) + "  >", () => Panel(h, atHangar, tab, name)));
        }
        void Preview(string key, string? label = null) => rows.Add(new(T("preview") + " · " + T(label ?? key), () =>
        {
            Game1.exitActiveMenu();
            previewRadius = Radius(h, key);
            previewTime = 4;
        }, Enabled: Flying(h)));

        string page = Pages[tab];
        string? description = null;
        switch (group ?? page)
        {
            case "overview":
                rows.Add(new(T(Flying(h) ? "recall" : "launch"), () => { ToggleFlight(h); Game1.exitActiveMenu(); Game1.playSound("smallSelect"); }, new Color(162, 222, 237)));
                rows.Add(new(T("charge"), () => OpenGems(h, false, Back)));
                Toggles("magnet", "sounds");
                int detail = Setting(h, "effects", Modes, 0);
                Cycle("effects", Modes, detail, T("effects" + detail));
                Range("magnet"); Preview("magnet");
                description = T("tool-help") + "^" + T("today", new
                {
                    hits = today[(int)Job.Guard], wood = today[(int)Job.Wood], rocks = today[(int)Job.Mine],
                    soil = today[(int)Job.Hoe], water = today[(int)Job.Water], crops = today[(int)Job.Harvest], mow = today[(int)Job.Mow]
                });
                break;
            case Guard:
                Toggles(Guard); Range(Guard);
                Toggles("laser", "emp", "shield"); Preview(Guard);
                description = T("guard-info");
                break;
            case Wood:
                Toggles(Wood); Range(Wood); Groups("species", "woodTypes", "woodAreas"); Preview(Wood);
                description = T("wood-info");
                break;
            case "species": Toggles("oak", "maple", "pine", "mahogany", "mushroom", "mystic", "special"); break;
            case "woodTypes": Toggles("mature", "young", "seed", "stump", "bigStump", "log", "twig"); break;
            case "woodAreas": Toggles("wild", "woodFarm", "woodIsland", "town"); description = T("wood-info"); break;
            case Mine:
                Toggles(Mine); Range(Mine);
                int mode = Setting(h, "strategy", Modes, 1);
                Cycle("strategy", Modes, mode, T("strategy" + mode));
                Groups("rocks", "ores", "mineAreas");
                Toggles("crates"); Preview(Mine);
                description = T("mine-info");
                break;
            case "rocks": Toggles("rock", "mineRock", "lavaRock", "boulder"); break;
            case "ores": Toggles("copper", "iron", "gold", "iridium", "radioactive", "gem", "geode", "otherOre"); break;
            case "mineAreas": Toggles("mines", "skull", "quarry", "volcano", "mineFarm", "mineIsland"); break;
            case "farm":
                Toggles("hoe");
                Cycle("size", Sizes, HoeSize(h), $"{HoeSize(h)} × {HoeSize(h)}");
                Toggles("water"); Range("water");
                Toggles("scythe"); Range("harvest");
                Groups("cleanup", "crops"); Preview("water", "can"); Preview("harvest", "scythe");
                description = T("hoe-help");
                break;
            case "crops":
                Toggles("harvest", "single", "regrow", "flowers", "bees", "fruit", "forage");
                description = T("farm-info");
                break;
            case "cleanup":
                Toggles("weeds", "caveGrass", "pasture", "blueGrass");
                description = T("cleanup-info");
                break;
            case "battery":
                Cycle("hold", Reserves, Reserve(h), Reserve(h).ToString()); Toggles("overnight");
                rows.Add(new(T("charge"), () => OpenGems(h, false, Back)));
                rows.Add(new(T("store"), () => OpenGems(h, true, Back), Enabled: atHangar,
                    Subtitle: atHangar ? T("reserve", new { count = chest.Items.OfType<Item>().Sum(i => i.Stack) }) : T("dock-only")));
                if (atHangar)
                {
                    bool safe = !Flying(h) && chest.isEmpty();
                    rows.Add(new(T("permit"), () => ConfirmRemoval(h, Back), Enabled: safe,
                        Subtitle: !safe ? T("permit-hint") : demolitionPermit == h.id.Value ? T("permit-ready") : null));
                }
                description = T("battery-info");
                break;
        }
        Game1.activeClickableMenu = new CommerceServicesMenu(T(group ?? "title"), text.Get("services.back"),
            group == null ? null : Back, rows.ToArray(), description, tabs: tabs, selectedTab: tab, fitDescription: true,
            drawBanner: page is "overview" or "battery" ? (b, box) => DrawStatus(b, box, h) : null);
    }
}
