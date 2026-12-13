using System;
using System.Collections.Generic;
using System.Linq;
using StardewModdingAPI;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class GardenMarket
{
    private const string Prefix = "(O)tsxwslk.CommerceMod_";
    private const string Special = Prefix + "SpecialBouquet_";
    internal const int BouquetCategory = -10001;
    internal const int DriedCategory = -10002;
    internal const int OilCategory = -10003;
    private static GardenMarket? cached;
    private readonly int date = Game1.Date.TotalDays;
    private readonly bool garden = CommerceBoard.GardenUnlocked();
    private readonly bool workbench = CommerceBoard.HasCompleted(Game1.getFarm());
    private readonly Dictionary<string, int> categories = new();
    private readonly Dictionary<string, int> bouquetSeasons = new();
    private readonly NPC[] birthdays = Array.Empty<NPC>();
    private readonly string[] fresh = Array.Empty<string>();
    private readonly string[] dried = Array.Empty<string>();
    private readonly string[] oils = Array.Empty<string>();
    internal readonly BouquetWorkbench.Recipe[] Recipes = Array.Empty<BouquetWorkbench.Recipe>();
    internal readonly Dictionary<string, GardenProcessing.Process[]> Processes = new();
    internal readonly string[] Featured = Array.Empty<string>();

    internal static void Reset() => cached = null;

    internal static GardenMarket Today
    {
        get
        {
            if (cached is null || cached.date != Game1.Date.TotalDays || cached.garden != CommerceBoard.GardenUnlocked()
                || cached.workbench != CommerceBoard.HasCompleted(Game1.getFarm()))
                cached = new GardenMarket();
            return cached;
        }
    }

    private GardenMarket()
    {
        if (!workbench)
            return;
        var machines = DataLoader.Machines(Game1.content);
        if (machines.TryGetValue("(BC)" + CommerceBoard.WorkbenchId, out var bench))
        {
            Recipes = BouquetWorkbench.Recipes(bench).Where(recipe => ItemRegistry.GetData(recipe.OutputId) is not null
                && recipe.Materials.All(material => ItemRegistry.GetData(material.Id) is not null)).ToArray();
            foreach (var recipe in Recipes)
            {
                categories[recipe.OutputId] = BouquetCategory;
                bouquetSeasons[recipe.OutputId] = Array.IndexOf(BouquetWorkbench.Seasons, recipe.Season);
            }
        }
        if (garden)
        {
            fresh = GardenProcessing.Flowers.Where(id => ItemRegistry.GetData(id) is not null).ToArray();
            foreach (string flower in fresh)
            {
                categories[flower] = Object.flowersCategory;
                Processes[flower] = GardenProcessing.Processes(flower, machines).ToArray();
                foreach (var process in Processes[flower])
                {
                    if (process.ItemId == GardenProcessing.EssentialOil)
                        categories[GardenProcessing.OilId(flower)] = OilCategory;
                    else
                        categories[process.ItemId] = DriedCategory;
                }
            }
            dried = categories.Where(pair => pair.Value == DriedCategory).Select(pair => pair.Key).ToArray();
            oils = categories.Where(pair => pair.Value == OilCategory).Select(pair => pair.Key).ToArray();
            var tomorrow = new WorldDate { TotalDays = date + 1 };
            birthdays = RetailVillagers.Residents().Where(npc => npc.GetData() is { } data && (npc.isBirthday()
                || (data.BirthDay == tomorrow.DayOfMonth && data.BirthSeason == (Season)tomorrow.SeasonIndex))).ToArray();
        }
        Featured = Festival(Game1.season, Game1.dayOfMonth).Items.Where(categories.ContainsKey).ToArray();
    }

    internal static (string Name, int Days, string[] Items) Festival(Season season, int day)
    {
        var festival = season switch
        {
            Season.Spring => ("dance", 24, new[] { CommerceBoard.BouquetId, Special + "LoveLetter" }),
            Season.Summer => ("jellies", 28, new[] { Special + "SeaAndStars", Prefix + "GardenPlumbago", Prefix + "GardenLisianthus" }),
            Season.Fall => ("fair", 16, new[] { Prefix + "FallBouquet", Special + "GoldenFields" }),
            _ => ("star", 25, new[] { Special + "WinterCarol", Prefix + "GardenPoinsettia" })
        };
        int days = festival.Item2 - day;
        return (festival.Item1, days, days is >= 0 and <= 2 ? festival.Item3 : Array.Empty<string>());
    }

    internal string? Forecast(ITranslationHelper translation)
    {
        if (Featured.Length == 0)
            return null;
        var festival = Festival(Game1.season, Game1.dayOfMonth);
        return translation.Get(festival.Days == 0 ? "garden.today" : "garden.soon", new
        {
            festival = translation.Get("garden." + festival.Name).ToString(), days = festival.Days,
            items = string.Join(" · ", Featured.Select(id => GardenProcessing.DisplayName(id)))
        });
    }

    internal int? Category(string id) => categories.TryGetValue(id, out int category) ? category : null;

    internal bool SameSeason(string a, string b) => bouquetSeasons.TryGetValue(a, out int season)
        && bouquetSeasons.TryGetValue(b, out int other) && season == other;

    internal MarketShopping.Wish? Pick(NPC buyer, int seed, int quantity)
    {
        if (categories.Count == 0)
            return null;
        var random = new Random(seed);
        string? id = null;
        if (Featured.Length > 0)
        {
            int days = Festival(Game1.season, Game1.dayOfMonth).Days;
            if (random.Next(100) < (days switch { 2 => 22, 1 => 48, _ => 35 }))
                id = random.Next(2) == 0 ? Featured[0] : Featured[random.Next(Featured.Length)];
        }
        id ??= BirthdayGift(buyer, random);
        if (id is null && random.Next(100) < (garden ? 24 : 7))
        {
            int roll = random.Next(100);
            if (roll < 37 && fresh.Length > 0)
                id = PickFlower(fresh, random);
            else if (roll >= 75 && dried.Length > 0 && (roll < 90 || oils.Length == 0))
                id = PickFlower(dried, random);
            else if (roll >= 90 && oils.Length > 0)
                id = PickFlower(oils, random);
            else
                id = PickBouquet(random);
        }
        return id is null ? null : new MarketShopping.Wish(id, categories[id], quantity);
    }

    private static string PickFlower(string[] options, Random random)
    {
        if (options.Length == 16 && random.Next(4) != 0)
            return options[Game1.seasonIndex * 4 + random.Next(4)];
        return options[random.Next(options.Length)];
    }

    private string? PickBouquet(Random random)
    {
        bool current = random.Next(100) < 60;
        var pool = Recipes.Where(recipe => (bouquetSeasons[recipe.OutputId] == Game1.seasonIndex) == current).ToArray();
        if (pool.Length == 0)
            pool = Recipes;
        var basic = pool.Where(recipe => !recipe.IsSpecial).ToArray();
        if (basic.Length > 0 && random.Next(2) == 0)
            pool = basic;
        return pool.Length == 0 ? null : pool[random.Next(pool.Length)].OutputId;
    }

    private string? BirthdayGift(NPC buyer, Random random)
    {
        foreach (NPC recipient in birthdays)
        {
            if (recipient == buyer)
                continue;
            bool close = recipient.GetData().FriendsAndFamily?.ContainsKey(buyer.Name) == true
                || buyer.GetData()?.FriendsAndFamily?.ContainsKey(recipient.Name) == true;
            if (random.Next(100) >= (close ? 65 : 8))
                continue;
            var choices = Recipes.Where(recipe => recipe.IsSpecial).Select(recipe => new
            {
                recipe.OutputId,
                Taste = recipe.Materials.Where(m => m.Id != "(O)771").Select(m => recipient.getGiftTasteForThisItem(ItemRegistry.Create(m.Id)) switch
                {
                    NPC.gift_taste_love => 4, NPC.gift_taste_like => 2, NPC.gift_taste_neutral => 1, _ => 0
                }).DefaultIfEmpty().Average()
            });
            return choices.OrderByDescending(choice => choice.Taste).ThenBy(_ => random.Next()).FirstOrDefault()?.OutputId;
        }
        return null;
    }
}
