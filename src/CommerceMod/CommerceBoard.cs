using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;

namespace CommerceMod;

internal sealed partial class CommerceBoard
{
    internal const string WorkbenchId = "tsxwslk.CommerceMod_BouquetWorkbench";
    internal const string BouquetId = "(O)tsxwslk.CommerceMod_SpringBouquet";
    internal static bool IsBasicBouquet(Item item) => item.QualifiedItemId is BouquetId
        or "(O)tsxwslk.CommerceMod_SummerBouquet" or "(O)tsxwslk.CommerceMod_FallBouquet" or "(O)tsxwslk.CommerceMod_WinterBouquet";
    internal static bool IsBouquet(Item item) => IsBasicBouquet(item)
        || item.QualifiedItemId.StartsWith("(O)tsxwslk.CommerceMod_SpecialBouquet_", StringComparison.Ordinal);

    // Daffodils and dandelions are filed under forage instead of flowers in Data/Objects.
    private static bool IsFreshFlower(Item item) => item is StardewValley.Object flower && !flower.bigCraftable.Value
        && !IsBouquet(item) && (flower.Category == StardewValley.Object.flowersCategory || item.QualifiedItemId is "(O)18" or "(O)22");

    // Fava beans inherit the original spring crop IDs so planted crops and stored stacks survive updates.
    internal static readonly string[] SpringProduce =
    {
        "(O)tsxwslk.CommerceMod_PakChoi", "(O)tsxwslk.CommerceMod_ShepherdsPurse", "(O)tsxwslk.CommerceMod_CrownDaisy"
    };
    internal static readonly string[] SpringSeeds = SpringProduce.Select(id => id + "Seeds").ToArray();
    internal const string QuailId = "tsxwslk.CommerceMod_Quail";
    internal const string QuailEggId = "(O)tsxwslk.CommerceMod_QuailEgg";
    private const string SeaBassId = "(O)tsxwslk.CommerceMod_SeaBass";
    private const string SeafoodRecipe = "tsxwslk.CommerceMod_SeaBassSeaweedSoup";
    internal const string MeatTastingRecipe = "tsxwslk.CommerceMod_MeatTastingPlatter";
    private const string MeatTastingPlatterId = "(O)tsxwslk.CommerceMod_MeatTastingPlatter";
    internal static readonly string[] MarnieMeats =
    {
        "(O)tsxwslk.CommerceMod_ChickenMeat", "(O)tsxwslk.CommerceMod_Pork",
        "(O)tsxwslk.CommerceMod_DuckMeat", "(O)tsxwslk.CommerceMod_RabbitMeat",
        "(O)tsxwslk.CommerceMod_Beef", "(O)tsxwslk.CommerceMod_Mutton",
        "(O)tsxwslk.CommerceMod_GooseMeat", "(O)tsxwslk.CommerceMod_Venison"
    };
    private static readonly string[] MeatRecipes =
    {
        "tsxwslk.CommerceMod_ChickenRoast", "tsxwslk.CommerceMod_BeefStew", "tsxwslk.CommerceMod_PorkChop",
        "tsxwslk.CommerceMod_ParsnipDuck", "tsxwslk.CommerceMod_TomatoRabbit", "tsxwslk.CommerceMod_YamMutton",
        "tsxwslk.CommerceMod_CranberryGoose", "tsxwslk.CommerceMod_WinterRootVenison"
    };
    private const string Accepted = "accepted";
    private const string Completed = "completed";
    private const string Expired = "expired";
    private const int ArknightsVisitDays = 2;
    private sealed record Material(string Id, int Count, string[]? Alternatives = null, string? NameKey = null,
        Func<Item, bool>? Filter = null)
    {
        internal bool Matches(Item item) => Filter?.Invoke(item)
            ?? (item.QualifiedItemId == Id || Alternatives?.Contains(item.QualifiedItemId) == true);
    }

    private sealed record Commission(string TextKey, string SaveKey, string QuestId,
        Material[] Materials, Func<bool> RewardAvailable, Action? GrantReward = null,
        int GoldReward = 0, string? PortraitAsset = null, bool Weekly = false, Func<Farm, bool>? Prerequisite = null,
        Season? AvailableSeason = null, string? RecipeId = null, Action? OnAccept = null)
    {
        internal string LastDeliveryKey => SaveKey + "LastDeliveredDay";
        internal string DueDayKey => SaveKey + "DueDay";
    }

    private static readonly Commission Bouquet = new("bouquet", "tsxwslk.CommerceMod/BouquetCommission",
        "tsxwslk.CommerceMod_BouquetCommission", new Material[] { new("(O)388", 20), new("(O)771", 10) },
        () => ItemRegistry.GetData("(BC)" + WorkbenchId) is not null && CraftingRecipe.craftingRecipes.ContainsKey(WorkbenchId),
        () => Game1.player.craftingRecipes.TryAdd(WorkbenchId, 0));

    private static readonly Commission Garden = new("garden", "tsxwslk.CommerceMod/GardenCommission",
        "tsxwslk.CommerceMod_GardenCommission", new Material[]
        {
            new("(O)591", 10, NameKey: "commission.garden.flowers", Filter: IsFreshFlower),
            new(BouquetId, 3, NameKey: "commission.garden.bouquets", Filter: IsBasicBouquet),
            new("(O)771", 30)
        },
        () => GardenProcessing.Seeds.All(id => ItemRegistry.GetData(id) is not null), Prerequisite: HasCompleted);

    private static readonly Commission Pierre = new("pierre", "tsxwslk.CommerceMod/PierreCommission",
        "tsxwslk.CommerceMod_PierreCommission", new Material[] { new("(O)24", 8), new("(O)188", 4) },
        () => SpringSeeds.Concat(SpringProduce).All(id => ItemRegistry.GetData(id) is not null));

    private static readonly Commission Marnie = new("marnie", "tsxwslk.CommerceMod/MarnieCommission",
        "tsxwslk.CommerceMod_MarnieCommission",
        new Material[] { new("(O)176", 8, new[] { "(O)180", "(O)174", "(O)182" }, "gus-order.chicken-eggs") },
        () => Game1.farmAnimalData.ContainsKey(QuailId) && ItemRegistry.GetData(QuailEggId) is not null,
        Prerequisite: farm => farm.buildings.Any(building => !building.isUnderConstruction()
            && building.GetIndoors() is AnimalHouse && building.GetData()?.ValidOccupantTypes?.Contains("Coop") == true));

    private static readonly Commission[] SeasonalTastings =
    {
        SeasonalTasting(Season.Spring, "(O)192", "(O)190"),
        SeasonalTasting(Season.Summer, "(O)256", "(O)260"),
        SeasonalTasting(Season.Fall, "(O)272", "(O)280"),
        SeasonalTasting(Season.Winter, "(O)412", "(O)416")
    };

    private static Commission SeasonalTasting(Season season, string firstVegetable, string secondVegetable)
    {
        string quest = $"{season}Tasting";
        string recipe = $"tsxwslk.CommerceMod_Roasted{season}Vegetables";
        return new Commission(season.ToString().ToLowerInvariant() + "-tasting", $"tsxwslk.CommerceMod/{quest}",
            $"tsxwslk.CommerceMod_{quest}", new Material[] { new(firstVegetable, 3), new(secondVegetable, 3), new("(O)247", 1) },
            () => ItemRegistry.GetData("(O)" + recipe) is not null && CraftingRecipe.cookingRecipes.ContainsKey(recipe),
            () => Game1.player.cookingRecipes.TryAdd(recipe, 0), AvailableSeason: season, RecipeId: recipe);
    }

    private static readonly Commission SeafoodTasting = new("seafood-tasting", "tsxwslk.CommerceMod/SeafoodTasting",
        "tsxwslk.CommerceMod_SeafoodTasting",
        new Material[] { new(SeaBassId, 3), new("(O)152", 2) },
        () => ItemRegistry.GetData("(O)" + SeafoodRecipe) is not null && CraftingRecipe.cookingRecipes.ContainsKey(SeafoodRecipe),
        () => Game1.player.cookingRecipes.TryAdd(SeafoodRecipe, 0), RecipeId: SeafoodRecipe);

    private static readonly Commission JiangnanTasting = new("jiangnan", "tsxwslk.CommerceMod/JiangnanTasting",
        "tsxwslk.CommerceMod_JiangnanTasting", new Material[]
        {
            new("(O)423", 8),
            new("(O)176", 4, new[] { "(O)180", "(O)174", "(O)182" }, "gus-order.chicken-eggs"),
            new("(O)247", 1)
        }, Jiangnan.RewardsAvailable, Jiangnan.GrantRewards,
        Prerequisite: _ => GusOrder.GetStarterOrder() is { Delivered: true });

    private static readonly Commission MeatTasting = new("meat-tasting", "tsxwslk.CommerceMod/MeatTasting",
        "tsxwslk.CommerceMod_MeatTasting", new Material[] { new(MeatTastingPlatterId, 1) },
        () => HasCookingRecipe(MeatTastingRecipe) && MeatRecipes.All(HasCookingRecipe)
            && MarnieMeats.All(id => ItemRegistry.GetData(id) is not null),
        GrantReward: () => UnlockMeatMenu(Game1.getFarm()), RecipeId: MeatTastingRecipe,
        OnAccept: () => Game1.player.cookingRecipes.TryAdd(MeatTastingRecipe, 0),
        Prerequisite: farm => FarmRestaurant.GetBuildings(farm).Any(building => !FarmRestaurant.IsBar(building)
            && FarmRestaurant.GetRoom(building) is not null) && MarketLedger.DiningCovers(farm) >= MarketLedger.StableDiningCovers);

    private static bool HasCookingRecipe(string id) => ItemRegistry.GetData("(O)" + id) is not null
        && CraftingRecipe.cookingRecipes.ContainsKey(id);

    private static void UnlockMeatMenu(Farm farm)
    {
        farm.modData[MeatSupplyKey] = "1";
        Game1.player.cookingRecipes.Remove(MeatTastingRecipe);
        foreach (string recipe in MeatRecipes)
            if (HasCookingRecipe(recipe))
                Game1.player.cookingRecipes.TryAdd(recipe, 0);
    }

    private static readonly Commission[] ArknightsCommissions =
    {
        new("texas", "tsxwslk.CommerceMod/TexasCommission", "tsxwslk.CommerceMod_TexasCommission",
            new Material[] { new("(O)424", 2), new("(O)24", 2) }, () => true,
            GoldReward: 500, PortraitAsset: "Mods/tsxwslk.CommerceMod/TexasPortrait", Weekly: true),
        new("exusiai", "tsxwslk.CommerceMod/ExusiaiCommission", "tsxwslk.CommerceMod_ExusiaiCommission",
            new Material[] { new("(O)613", 3), new("(O)340", 2) }, () => true,
            GoldReward: 650, PortraitAsset: "Mods/tsxwslk.CommerceMod/ExusiaiPortrait", Weekly: true)
    };
    private static readonly Commission[] Commissions = new[] { Bouquet, Garden, Pierre, Marnie }.Concat(SeasonalTastings)
        .Append(SeafoodTasting).Append(JiangnanTasting).Append(MeatTasting).Concat(ArknightsCommissions).ToArray();

    private const string MeatSupplyKey = "tsxwslk.CommerceMod/MeatSupplyUnlocked";

    private readonly ITranslationHelper translation;
    private readonly IGameContentHelper content;
    private readonly MarketLedger ledger;
    private readonly ProcurementContracts contracts;

    internal CommerceBoard(ITranslationHelper translation, IGameContentHelper content, MarketLedger ledger, ProcurementContracts contracts)
    {
        this.translation = translation;
        this.content = content;
        this.ledger = ledger;
        this.contracts = contracts;
        GameLocation.RegisterTileAction(BoardAction, (location, _, who, tile) =>
        {
            if (!who.IsLocalPlayer || location != Game1.currentLocation || !CanUseBoard(tile))
                return false;
            Game1.activeClickableMenu = new CommerceBoardMenu(this, translation, tile);
            Game1.playSound("bigSelect");
            return true;
        });
    }

    internal static void RegisterQueries()
    {
        GameStateQuery.Register("tsxwslk.CommerceMod_SpringSeedsUnlocked", (_, _) => SpringSeedsUnlocked());
        GameStateQuery.Register("tsxwslk.CommerceMod_GardenUnlocked", (_, _) => GardenUnlocked());
        GameStateQuery.Register("tsxwslk.CommerceMod_QuailUnlocked", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId && GetState(Game1.getFarm(), Marnie) == Completed);
        GameStateQuery.Register("tsxwslk.CommerceMod_MeatTrialAvailable", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId
            && GetState(Game1.getFarm(), MeatTasting) == Accepted);
        GameStateQuery.Register("tsxwslk.CommerceMod_MeatSupplyUnlocked", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId
            && HasMeatSupply(Game1.getFarm()));
    }

    internal static bool HasCompleted(Farm farm) => GetState(farm, Bouquet) == Completed;
    internal static bool JiangnanUnlocked() => Context.IsWorldReady && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId
        && GetState(Game1.getFarm(), JiangnanTasting) == Completed;
    internal static bool GardenUnlocked() => Context.IsWorldReady && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId
        && GetState(Game1.getFarm(), Garden) == Completed;
    internal static bool SpringSeedsUnlocked() => Context.IsWorldReady && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId
        && GetState(Game1.getFarm(), Pierre) == Completed;
    internal static bool HasMeatSupply(Farm farm) => farm.modData.ContainsKey(MeatSupplyKey);
    internal static bool HasCompletedSeasonalTasting(Farm farm) =>
        SeasonalTastings.Any(commission => GetState(farm, commission) == Completed);

    internal static IEnumerable<string> GetLearnedSeasonalDishes() => SeasonalTastings
        .Where(commission => commission.RecipeId is string recipe && Game1.player.cookingRecipes.ContainsKey(recipe))
        .Select(commission => "(O)" + commission.RecipeId);
    private const string Welcome = "tsxwslk.CommerceMod_BoardWelcome";
    private const string SeenKey = "tsxwslk.CommerceMod/BoardSeen";
    private int markerTick;
    private string marker = "";

    private const string BoardAction = "tsxwslk.CommerceMod_Board";

    internal static bool CanUseBoard(Point tile) => MarketStock.IsCommerceFarmHost()
        && Game1.currentLocation is Farm farm && farm == Game1.getFarm()
        && Utility.tileWithinRadiusOfPlayer(tile.X, tile.Y, 1, Game1.player)
        && farm.doesTileHaveProperty(tile.X, tile.Y, "Action", "Buildings") == BoardAction;

    internal void DrawAvailableMarker(SpriteBatch batch)
    {
        if (Game1.eventUp || !MarketStock.IsCommerceFarmHost() || Game1.currentLocation is not Farm farm
            || !farm.TryGetMapPropertyAs("CommerceBoardRoof", out Point roof, false))
            return;
        Vector2 position = roof.ToVector2() * Game1.tileSize + new Vector2(Game1.tileSize / 2f, -20f);
        if (!Utility.isOnScreen(position, 24))
            return;
        int tick = (int)Game1.currentGameTime.TotalGameTime.TotalMilliseconds;
        if (markerTick == 0 || tick - markerTick >= 500)
        {
            markerTick = tick;
            var entries = Listings(includeHistory: false).ToList();
            var seen = Seen(farm);
            marker = entries.Any(entry => entry.Ready) ? "?"
                : entries.Any(entry => entry.Page == BoardPage.Available && !seen.Contains(entry.Notice)) ? "!" : "";
        }
        if (marker.Length == 0)
            return;
        position.Y += 4f * (float)Math.Sin(tick / 250.0);
        Vector2 screen = Game1.GlobalToLocal(Game1.viewport, position);
        Vector2 origin = Game1.dialogueFont.MeasureString(marker) / 2;
        batch.DrawString(Game1.dialogueFont, marker, screen + new Vector2(2, 3), Color.Black * 0.8f, 0, origin, 1.5f, SpriteEffects.None, 1);
        batch.DrawString(Game1.dialogueFont, marker, screen, marker == "?" ? Color.LimeGreen : Color.Gold, 0, origin, 1.5f, SpriteEffects.None, 1);
    }

    private static HashSet<string> Seen(Farm farm) => new((farm.modData.GetValueOrDefault(SeenKey) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries));

    internal void MarkSeen(BoardEntry entry, IEnumerable<BoardEntry> entries)
    {
        if (entry.Page != BoardPage.Available)
            return;
        Farm farm = Game1.getFarm();
        var seen = Seen(farm);
        if (seen.Add(entry.Notice))
        {
            seen.IntersectWith(entries.Where(e => e.Page == BoardPage.Available).Select(e => e.Notice));
            farm.modData[SeenKey] = string.Join('|', seen);
            markerTick = 0;
        }
    }

    internal static string FormatDate(int day)
    {
        var date = new WorldDate { TotalDays = day };
        return Utility.getDateStringFor(date.DayOfMonth, date.SeasonIndex, date.Year);
    }

    private bool Accept(Commission commission)
    {
        Farm farm = Game1.getFarm();
        if (!MarketStock.IsCommerceFarmHost() || !CanAccept(farm, commission))
            return false;
        farm.modData[commission.SaveKey] = Accepted;
        if (commission.Weekly || commission.AvailableSeason is not null)
            RecordDueDay(farm, commission);
        commission.OnAccept?.Invoke();
        SyncJournal(farm, commission);
        return true;
    }

    private DeliveryGoods[] Goods(Commission commission) => commission.Materials.Select(material => new DeliveryGoods(
        material.Id, material.Count, material.NameKey is string key ? translation.Get(key).ToString()
            : ItemRegistry.GetDataOrErrorItem(material.Id).DisplayName, material.Matches)).ToArray();

    private bool TryDeliver(Commission commission, DeliveryPlan plan)
    {
        Farm farm = Game1.getFarm();
        if (!MarketStock.IsCommerceFarmHost() || GetState(farm, commission) != Accepted
            || !commission.RewardAvailable() || commission.Prerequisite?.Invoke(farm) == false
            || !plan.Take(Goods(commission)))
            return false;
        Farmer player = Game1.player;
        farm.modData[commission.SaveKey] = Completed;
        commission.GrantReward?.Invoke();
        if (commission.GoldReward > 0)
        {
            player.Money = (int)Math.Min(int.MaxValue, (long)player.Money + commission.GoldReward);
            ledger.RecordOrderDelivery(farm, new MarketLedger.OrderDelivery("", 0, commission.GoldReward,
                $"commission.{commission.TextKey}.title"));
        }
        RecordLastDelivery(farm, commission);
        farm.modData.Remove(commission.DueDayKey);
        CommerceJournal.Complete(commission.QuestId);
        return true;
    }

    internal void RefreshProgress()
    {
        markerTick = 0;
        Farm farm = Game1.getFarm();
        foreach (Commission commission in Commissions.Where(c => GetState(farm, c) == Accepted))
            SyncJournal(farm, commission);
        GusOrder.SyncJournal();
        contracts.SyncJournal();
    }

    internal void SyncJournal()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        Farm farm = Game1.getFarm();
        markerTick = 0;
        if (!Game1.player.hasOrWillReceiveMail(Welcome) && DataLoader.Mail(Game1.content).ContainsKey(Welcome))
            Game1.player.mailbox.Add(Welcome);

        // Some older farms recorded the supply unlock but not the tasting itself.
        if (HasMeatSupply(farm) && !farm.modData.ContainsKey(MeatTasting.SaveKey))
            farm.modData[MeatTasting.SaveKey] = Completed;
        if (GetState(farm, MeatTasting) == Completed)
            UnlockMeatMenu(farm);
        else if (GetState(farm, MeatTasting) == Accepted && HasCookingRecipe(MeatTastingRecipe))
            Game1.player.cookingRecipes.TryAdd(MeatTastingRecipe, 0);

        foreach (Commission commission in Commissions)
        {
            // The old one-time orders saved completion without a delivery date.
            if (commission.Weekly && GetState(farm, commission) == Completed && GetLastDelivery(farm, commission) is null
                && !farm.modData.ContainsKey(commission.SaveKey + "/CycleStart"))
                farm.modData[commission.SaveKey + "/CycleStart"] = Game1.Date.TotalDays.ToString(CultureInfo.InvariantCulture);
            // Before seasonal deadlines, the summer tasting could be accepted in any season.
            if (commission.AvailableSeason is Season season && farm.modData.GetValueOrDefault(commission.SaveKey) == Accepted
                && GetDueDay(farm, commission) is null)
            {
                if (Game1.season == season)
                    RecordDueDay(farm, commission);
                else
                    farm.modData[commission.SaveKey] = Expired;
            }
            // Previously accepted Arknights commissions had no timer.
            if (commission.Weekly && GetState(farm, commission) == Accepted && GetDueDay(farm, commission) is null)
                RecordDueDay(farm, commission);
            SyncJournal(farm, commission);
        }
        UpdateHistory();
    }

    private void SyncJournal(Farm farm, Commission commission)
    {
        if (GetState(farm, commission) == Accepted)
        {
            string objective = Text(commission, "journal", Details(commission));
            if (GetDueDay(farm, commission) is int due)
                objective += " " + Deadline(commission, due);
            string progress = string.Join(translation.Get("commission.material-separator").ToString(), Goods(commission).Select(g => g.Progress));
            CommerceJournal.Track(commission.QuestId, Text(commission, "title"), objective, progress);
        }
        else
            CommerceJournal.Remove(commission.QuestId);
    }

    private string Text(Commission commission, string key, object? tokens = null)
    {
        string group = commission.AvailableSeason is not null && key != "title" ? "seasonal-tasting" : commission.TextKey;
        return translation.Get($"commission.{group}.{key}", tokens);
    }

    private string Deadline(Commission commission, int due) => translation.Get(
        commission.AvailableSeason is null ? "commission.visit-deadline" : "commission.season-deadline", new { date = FormatDate(due) });

    private object Details(Commission commission) => new
    {
        materials = string.Join(translation.Get("commission.material-separator").ToString(), Goods(commission).Select(g => $"{g.Name} ×{g.Count}")),
        reward = commission.GoldReward,
        dish = commission.RecipeId is string recipe ? ItemRegistry.GetDataOrErrorItem("(O)" + recipe).DisplayName : ""
    };

    private static string? GetState(Farm farm, Commission commission)
    {
        string? state = farm.modData.GetValueOrDefault(commission.SaveKey);
        if (state == Accepted && ((commission.AvailableSeason is Season season && Game1.season != season)
            || (GetDueDay(farm, commission) is int due && Game1.Date.TotalDays > due)))
            return Expired;
        return state;
    }

    private static bool CanAccept(Farm farm, Commission commission)
    {
        string? state = GetState(farm, commission);
        if (commission.AvailableSeason is Season season)
            return Game1.season == season && state is (null or Expired);

        return state switch
        {
            null => commission.Prerequisite?.Invoke(farm) != false,
            Completed or Expired => GetNextOfferDay(farm, commission) is int day && Game1.Date.TotalDays >= day,
            _ => false
        };
    }

    private static int? GetNextOfferDay(Farm farm, Commission commission)
    {
        int? lastDay = GetState(farm, commission) switch
        {
            Completed when commission.Weekly => GetLastDelivery(farm, commission) ?? ReadDay(farm, commission.SaveKey + "/CycleStart"),
            Expired => GetDueDay(farm, commission),
            _ => null
        };
        return lastDay is int day ? GusOrder.GetNextWeekStart(day) : null;
    }

    private static int? GetDueDay(Farm farm, Commission commission) => ReadDay(farm, commission.DueDayKey);
    private static int? GetLastDelivery(Farm farm, Commission commission) => ReadDay(farm, commission.LastDeliveryKey);

    private static int? ReadDay(Farm farm, string key) =>
        int.TryParse(farm.modData.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out int day) ? day : null;

    private static int GetSeasonEnd() => Game1.Date.TotalDays + WorldDate.DaysPerMonth - Game1.dayOfMonth;

    private static void RecordDueDay(Farm farm, Commission commission)
    {
        int due = commission.AvailableSeason is null ? Game1.Date.TotalDays + ArknightsVisitDays - 1 : GetSeasonEnd();
        farm.modData[commission.DueDayKey] = due.ToString(CultureInfo.InvariantCulture);
    }

    private static void RecordLastDelivery(Farm farm, Commission commission) =>
        farm.modData[commission.LastDeliveryKey] = Game1.Date.TotalDays.ToString(CultureInfo.InvariantCulture);
}
