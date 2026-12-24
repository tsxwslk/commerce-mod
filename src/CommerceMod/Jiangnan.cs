using System;
using System.Linq;
using StardewModdingAPI;
using StardewValley;

namespace CommerceMod;

internal static class Jiangnan
{
    internal const string Prefix = "tsxwslk.CommerceMod_JN";
    internal const string ObjectPrefix = "(O)" + Prefix;
    // Store the pending seed id, not just a flag. A full backpack may delay delivery past a season change.
    private const string PendingKey = "tsxwslk.CommerceMod/JiangnanTrialSeeds";
    private const string Query = "tsxwslk.CommerceMod_Jiangnan";
    private static ITranslationHelper messages = null!;

    private static readonly string[] Dishes =
    {
        "ChestnutCake", "WatershieldSoup", "WildRiceBowl", "BraisedRiceStem", "GorgonEgg", "CrispArrowhead",
        "ArrowheadPork", "CeleryEgg", "CaltropFry", "OsmanthusTaro", "MalanTofu", "Qingtuan", "ToonEgg",
        "BayberryJuice", "LoquatSyrup"
    };
    private static readonly string[] WaterCrops = { "WaterChestnut", "Watershield", "WildRice", "GorgonNut", "Arrowhead", "WaterCelery" };
    internal static readonly string[] Vegetables = WaterCrops.Concat(new[] { "RiceStem", "Toon", "Soybean" }).ToArray();
    internal static readonly string[] Fruit = { "Loquat", "Bayberry" };
    internal static readonly string[] Forage = { "Malan", "Mugwort", "Caltrop" };
    internal static readonly string[] RewardIcons = Vegetables.Concat(Fruit).Concat(Forage)
        .Concat(new[] { "Osmanthus", "Culture", "Tofu", "Flour", "Starch" }).Concat(Dishes)
        .Select(k => ObjectPrefix + k).ToArray();

    internal static void Register(IModHelper helper, string modId, MapControlsConfig config)
    {
        messages = helper.Translation;
        GameStateQuery.Register(Query + "Unlocked", (_, _) => CommerceBoard.JiangnanUnlocked());
        // Pierre's stocklist skips season queries and applies the vanilla markup. Keep the commission mandatory.
        const string seedSeason = Query + "Seed";
        GameStateQuery.SeasonQueryKeys.Add(seedSeason);
        GameStateQuery.Register(seedSeason, (args, _) => args.Length == 2 && Context.IsWorldReady
            && SeedAvailable(args[1], Game1.season, Game1.dayOfMonth));
        GameStateQuery.Register(Query + "Loquat", (_, context) => context.Location?.SeedsIgnoreSeasonsHere() == true
            || InLoquatSeason(Game1.season, Game1.dayOfMonth));
        JiangnanFarming.Register(helper, modId, config);
        helper.Events.GameLoop.SaveLoaded += (_, _) => Refresh();
        helper.Events.GameLoop.DayStarted += (_, _) => Refresh();
        helper.Events.Player.InventoryChanged += (_, e) =>
        {
            if (e.IsLocalPlayer && MarketStock.IsCommerceFarmHost() && Game1.getFarm().modData.ContainsKey(PendingKey))
                DeliverTrialSeeds();
        };
    }

    private static bool InLoquatSeason(Season season, int day) => season == Season.Spring && day >= 15 || season == Season.Summer && day <= 14;

    internal static bool SeedAvailable(string seed, Season season, int day) => seed switch
    {
        "WaterChestnutSeeds" => season == Season.Spring,
        "SoybeanSeeds" => season is Season.Spring or Season.Summer,
        "WatershieldSeeds" => season == Season.Spring && day >= 15 || season == Season.Summer,
        "WildRiceSeeds" => season is Season.Summer or Season.Fall,
        "GorgonNutSeeds" => season == Season.Summer && day >= 15 || season == Season.Fall,
        "ArrowheadSeeds" => season == Season.Fall && day >= 15 || season == Season.Winter && day <= 7,
        "WaterCelerySeeds" => season != Season.Summer,
        _ => false
    };

    internal static bool InSeason(string id)
    {
        if (!id.StartsWith(ObjectPrefix, StringComparison.Ordinal))
            return true;
        if (!CommerceBoard.JiangnanUnlocked())
            return false;
        string name = id[ObjectPrefix.Length..];
        return name switch
        {
            "Malan" or "Mugwort" or "Toon" => Game1.season == Season.Spring,
            "Osmanthus" or "Caltrop" => Game1.season == Season.Fall,
            "Bayberry" => Game1.season == Season.Summer,
            "Loquat" => InLoquatSeason(Game1.season, Game1.dayOfMonth),
            "Arrowhead" => Game1.season == Season.Winter || Game1.season == Season.Fall && Game1.dayOfMonth >= 15,
            "RiceStem" => Game1.season is Season.Summer or Season.Fall,
            _ => SeedAvailable(name + "Seeds", Game1.season, Game1.dayOfMonth)
        };
    }

    internal static bool RewardsAvailable() => CraftingRecipe.craftingRecipes.ContainsKey(Prefix + "Culture")
        && Dishes.All(id => CraftingRecipe.cookingRecipes.ContainsKey(Prefix + id))
        && RewardIcons.All(id => ItemRegistry.GetData(id) is not null)
        && WaterCrops.Append("Soybean").All(id => ItemRegistry.GetData(ObjectPrefix + id + "Seeds") is not null
            && Crop.TryGetData(Prefix + id + "Seeds", out _))
        && new[] { "Toon", "Loquat", "Bayberry", "Osmanthus" }.All(id => ItemRegistry.GetData(ObjectPrefix + id + "Sapling") is not null
            && Game1.fruitTreeData.ContainsKey(Prefix + id + "Sapling"));

    internal static void GrantRewards()
    {
        string trial = Game1.season switch
        {
            Season.Spring when Game1.dayOfMonth < 15 => "WaterChestnutSeeds",
            Season.Spring => "WatershieldSeeds",
            Season.Summer => "WildRiceSeeds",
            _ => "WaterCelerySeeds"
        };
        Game1.getFarm().modData[PendingKey] = ObjectPrefix + trial;
        Refresh();
        if (Game1.getFarm().modData.ContainsKey(PendingKey))
            Game1.showRedMessage(messages.Get("jiangnan.full"));
    }

    private static void Refresh()
    {
        if (!MarketStock.IsCommerceFarmHost() || !CommerceBoard.JiangnanUnlocked())
            return;
        foreach (string dish in Dishes)
            if (CraftingRecipe.cookingRecipes.ContainsKey(Prefix + dish))
                Game1.player.cookingRecipes.TryAdd(Prefix + dish, 0);
        if (CraftingRecipe.craftingRecipes.ContainsKey(Prefix + "Culture"))
            Game1.player.craftingRecipes.TryAdd(Prefix + "Culture", 0);
        DeliverTrialSeeds();
        JiangnanForage.Refresh();
    }

    private static void DeliverTrialSeeds()
    {
        var data = Game1.getFarm().modData;
        if (!data.TryGetValue(PendingKey, out string id) || !CommerceBoard.JiangnanUnlocked()
            || ItemRegistry.Create(id, 5, allowNull: true) is not Item seeds || !Game1.player.couldInventoryAcceptThisItem(seeds))
            return;
        data.Remove(PendingKey);
        if (Game1.player.addItemToInventoryBool(seeds))
            Game1.showGlobalMessage(messages.Get("jiangnan.received", new { name = seeds.DisplayName }));
        else
            data[PendingKey] = id;
    }
}
