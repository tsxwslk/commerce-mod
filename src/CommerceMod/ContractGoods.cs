using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework.Content;
using StardewValley;
using StardewValley.GameData.FarmAnimals;
using StardewValley.GameData.Machines;
using StardewValley.GameData.Objects;
using StardewValley.Internal;
using StardewValley.TerrainFeatures;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class ContractGoods
{
    internal enum Kind { Crop, Animal, Processed, Garden }
    internal sealed record Good(string ItemId, string Name, string? Flavor, Kind Category, int Price, int MaxQuantity);
    private sealed record Source(Object Item, Kind Category, int ReadyDay, int Quantity);
    private const int BatchLimit = 6;
    private static readonly HashSet<string> GatheredSeeds = new(StringComparer.Ordinal)
    {
        "CarrotSeeds", "SummerSquashSeeds", "BroccoliSeeds", "PowdermelonSeeds"
    };
    private static readonly string[] SeedShops = { "SeedShop", "JojaMart" };
    private static readonly Lazy<HashSet<string>> VanillaItems = new(ReadVanillaItems);

    private readonly bool includeCornucopia;
    private readonly Farm farm = Game1.getFarm();
    private readonly int today = Game1.Date.TotalDays;
    private readonly Dictionary<string, int> stock = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> marketStock = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Source[]> gardenHarvests = new();
    private readonly Dictionary<string, int> reserved = new(StringComparer.Ordinal);
    private readonly HashSet<string> machines = new(StringComparer.Ordinal);
    private readonly Dictionary<int, HashSet<string>> shopSeeds = new();

    internal ContractGoods(bool includeCornucopia)
    {
        this.includeCornucopia = includeCornucopia;
        Utility.ForEachItem(item =>
        {
            if (item is Object { bigCraftable.Value: true })
                machines.Add(item.QualifiedItemId);
            else if (item is Object obj && item.Stack > 0)
            {
                stock[item.QualifiedItemId] = stock.GetValueOrDefault(item.QualifiedItemId) + item.Stack;
                string key = GardenProcessing.MarketId(obj);
                marketStock[key] = marketStock.GetValueOrDefault(key) + item.Stack;
            }
            return true;
        });
        foreach (string recipe in Game1.player.craftingRecipes.Keys)
        {
            if (!CraftingRecipe.craftingRecipes.TryGetValue(recipe, out string? data))
                continue;
            string[] fields = data.Split('/');
            if (fields.Length >= 4 && fields[3] == "true"
                && ArgUtility.Get(ArgUtility.SplitBySpace(fields[2]), 0) is string id)
                machines.Add(id.StartsWith("(BC)", StringComparison.Ordinal) ? id : "(BC)" + id);
        }
    }

    internal Good[] GetForDeadline(int due)
    {
        var deadline = new WorldDate { TotalDays = due };
        var season = (Season)deadline.SeasonIndex;
        IEnumerable<Source> crops = GetCrops(deadline);
        if (deadline.DayOfMonth < 7)
        {
            // A delivery week can straddle a season change. Harvests before the change can still be delivered that week.
            var previousSeason = new WorldDate { TotalDays = due - deadline.DayOfMonth };
            crops = crops.Concat(GetCrops(previousSeason));
        }
        var harvests = crops.ToArray();
        var sources = harvests.Where(crop => !GardenProcessing.Flowers.Contains(crop.Item.QualifiedItemId))
            .Concat(GetAnimalProducts(season, due)).ToArray();
        var goods = new Dictionary<(string Id, string? Flavor), Good>();
        foreach (Source source in sources)
            Add(source.Item, source.Category, source.Quantity);

        foreach ((string machineId, MachineData data) in DataLoader.Machines(Game1.content))
        {
            if (machineId == "(BC)" + CommerceBoard.WorkbenchId || !machines.Contains(machineId) || (!includeCornucopia && IsCornucopia(machineId))
                || data.OutputRules is null || data.IsIncubator)
                continue;
            Object? machine = ItemRegistry.Create(machineId, allowNull: true) as Object;
            if (machine is null)
                continue;

            foreach (Source source in sources)
            {
                Object input = (Object)source.Item.getOne();
                input.Stack = source.Quantity;
                if (!MachineDataUtility.TryGetMachineOutputRule(machine, data, MachineOutputTrigger.ItemPlacedInMachine,
                    input, Game1.player, farm, out MachineOutputRule rule, out MachineOutputTriggerRule trigger, out _, out _)
                    || rule.OutputItem is null)
                    continue;

                int cycles = source.Quantity / Math.Max(1, trigger.RequiredCount);
                foreach (var extra in data.AdditionalConsumedItems ?? Enumerable.Empty<MachineItemAdditionalConsumedItems>())
                    cycles = Math.Min(cycles, stock.GetValueOrDefault(ItemRegistry.QualifyItemId(extra.ItemId) ?? "") / Math.Max(1, extra.RequiredCount));
                int minutes = rule.DaysUntilReady >= 0 ? rule.DaysUntilReady * 1200 : Math.Max(1, rule.MinutesUntilReady);
                cycles = Math.Min(cycles, ((due - source.ReadyDay) * 1200 + 1190) / Math.Max(1, minutes));
                if (cycles < 1)
                    continue;

                foreach (MachineItemOutput entry in rule.OutputItem)
                {
                    if (!GameStateQuery.CheckConditions(entry.Condition, farm, Game1.player, inputItem: input))
                        continue;
                    Object? product = CreateOutput(entry, input);
                    if (product is not null && !ItemRegistry.HasItemId(product, input.QualifiedItemId))
                        Add(product, Kind.Processed, cycles * Math.Clamp(entry.MinStack, 1, BatchLimit),
                            ItemRegistry.QualifyItemId(product.GetPreservedItemId()));
                    if (rule.UseFirstValidOutput)
                        break;
                }
            }
        }
        gardenHarvests[due] = harvests;
        return goods.Values.OrderBy(good => good.ItemId, StringComparer.Ordinal).ThenBy(good => good.Flavor, StringComparer.Ordinal).ToArray();

        void Add(Object item, Kind kind, int quantity, string? flavor = null)
        {
            if (!Allowed(item) || item.Price <= 0 || quantity <= 0)
                return;
            string id = kind == Kind.Animal ? NormalizeAnimal(item.QualifiedItemId) : item.QualifiedItemId;
            var key = (id, flavor);
            int limit = Math.Min(quantity, BatchLimit);
            if (!goods.TryGetValue(key, out Good? previous) || previous.MaxQuantity < limit)
            {
                int price = id != item.QualifiedItemId && ItemRegistry.Create(id, allowNull: true) is Object standard
                    ? standard.Price : item.Price;
                goods[key] = new Good(id, item.DisplayName, flavor, kind, price, limit);
            }
        }
    }

    internal Good[] GetGardenGoods(int due)
    {
        if (!CommerceBoard.GardenUnlocked())
            return Array.Empty<Good>();
        return GardenGoods(gardenHarvests[due], due).GroupBy(good => (good.ItemId, good.Flavor))
            .Select(group => group.OrderByDescending(good => good.MaxQuantity).First())
            .OrderBy(good => good.ItemId, StringComparer.Ordinal).ThenBy(good => good.Flavor, StringComparer.Ordinal).ToArray();
    }

    // Plan against earlier weeks without moving anything out of the player's inventory.
    internal void ReserveGardenGoods(Good good, int quantity)
    {
        var garden = GardenMarket.Today;
        string id = good.Flavor is string flavor ? GardenProcessing.OilId(flavor) : good.ItemId;
        int stored = Math.Min(quantity, Math.Max(0, marketStock.GetValueOrDefault(id) - reserved.GetValueOrDefault(id)));
        int toMake = quantity - stored;
        reserved[id] = reserved.GetValueOrDefault(id) + quantity;
        if (toMake == 0)
            return;
        if (garden.Recipes.FirstOrDefault(recipe => recipe.OutputId == id) is { } bouquet)
        {
            foreach (var part in bouquet.Materials)
                reserved[part.Id] = reserved.GetValueOrDefault(part.Id) + part.Count * toMake;
            return;
        }
        foreach ((string flower, var processes) in garden.Processes)
        {
            if (good.Flavor is not null && good.Flavor != flower)
                continue;
            if (processes.FirstOrDefault(process => process.ItemId == good.ItemId) is { } recipe)
            {
                reserved[flower] = reserved.GetValueOrDefault(flower) + recipe.Count * toMake;
                break;
            }
        }
    }

    private IEnumerable<Good> GardenGoods(Source[] harvests, int due)
    {
        var garden = GardenMarket.Today;
        var supplies = harvests.GroupBy(source => source.Item.QualifiedItemId).ToDictionary(group => group.Key,
            group => group.OrderByDescending(source => source.Quantity).ThenBy(source => source.ReadyDay).First());
        int Available(string id, int by)
        {
            int stored = marketStock.GetValueOrDefault(id);
            int total = supplies.TryGetValue(id, out Source? source) && source.ReadyDay <= by ? Math.Max(stored, source.Quantity) : stored;
            return Math.Max(0, total - reserved.GetValueOrDefault(id));
        }

        foreach ((string flower, var processes) in garden.Processes)
        {
            if (garden.IsRare(flower) || !supplies.TryGetValue(flower, out var source))
                continue;
            int fresh = Math.Min(BatchLimit, Available(flower, due));
            if (fresh > 0)
                yield return new Good(flower, source.Item.DisplayName, null, Kind.Garden, source.Item.Price, fresh);
            foreach (var process in processes)
            {
                bool oil = process.ItemId == GardenProcessing.EssentialOil;
                if (!machines.Contains(process.Machine) || (!includeCornucopia && IsCornucopia(process.Machine)))
                    continue;
                string key = oil ? GardenProcessing.OilId(flower) : process.ItemId;
                int batches = 0;
                while (batches < 3)
                {
                    int start = due - (batches + 1) * process.Minutes / 1200;
                    if (start < today || Available(flower, start) < (batches + 1) * process.Count)
                        break;
                    batches++;
                }
                int amount = Math.Min(3, Available(key, due) + batches);
                if (amount == 0)
                    continue;
                int price = oil ? (int)(source.Item.Price * 7.5) : ItemRegistry.Create<Object>(key).Price;
                yield return new Good(process.ItemId, GardenProcessing.DisplayName(key), oil ? flower : null, Kind.Garden, price, amount);
            }
        }
        if (!machines.Contains("(BC)" + CommerceBoard.WorkbenchId))
            yield break;
        var weekStart = new WorldDate { TotalDays = due - 6 };
        var end = new WorldDate { TotalDays = due };
        foreach (var recipe in garden.Recipes)
        {
            if (recipe.Season != BouquetWorkbench.Seasons[weekStart.SeasonIndex] && recipe.Season != BouquetWorkbench.Seasons[end.SeasonIndex])
                continue;
            int amount = recipe.Materials.Min(m => Available(m.Id, due) / m.Count) + Available(recipe.OutputId, due);
            if (amount > 0)
            {
                Object bouquet = ItemRegistry.Create<Object>(recipe.OutputId);
                yield return new Good(recipe.OutputId, bouquet.DisplayName, null, Kind.Garden, bouquet.Price, Math.Min(3, amount));
            }
        }
    }

    private IEnumerable<Source> GetCrops(WorldDate deadline)
    {
        int due = deadline.TotalDays;
        int seasonStart = due - deadline.DayOfMonth + 1;
        var season = (Season)deadline.SeasonIndex;
        HashSet<string> seeds = GetShopSeeds(deadline);
        foreach ((string seedId, var crop) in DataLoader.Crops(Game1.content))
        {
            // Don't promise wild rice: the same seed may yield water bamboo on treated plots.
            bool waterCrop = seedId.StartsWith(Jiangnan.Prefix, StringComparison.Ordinal);
            if (waterCrop && (!CommerceBoard.JiangnanUnlocked() || seedId == Jiangnan.Prefix + "WildRiceSeeds"))
                continue;
            if (!crop.Seasons.Contains(season)
                || ItemRegistry.Create(crop.HarvestItemId, allowNull: true) is not Object item
                || (!Allowed(item) && !(CommerceBoard.GardenUnlocked() && GardenProcessing.Flowers.Contains(item.QualifiedItemId)))
                || item.Category == Object.SeedsCategory || item.Price <= 0)
                continue;

            string qualifiedSeed = ItemRegistry.QualifyItemId(seedId) ?? "";
            if (!farm.CheckItemPlantRules(seedId, false, farm.GetData()?.CanPlantHere ?? true, out _))
                continue;
            int ownedSeeds = stock.GetValueOrDefault(qualifiedSeed);
            int growth = crop.DaysInPhase.Sum();
            int readyDay = Math.Max(seasonStart, today) + growth;
            int stored = stock.GetValueOrDefault(item.QualifiedItemId);
            int obtainableSeeds = seeds.Contains(qualifiedSeed) ? BatchLimit : ownedSeeds;
            // Shop availability for these starts can change in the middle of a season.
            if (waterCrop && ownedSeeds == 0)
            {
                while (readyDay <= due && !Jiangnan.SeedAvailable(seedId[Jiangnan.Prefix.Length..], season,
                    readyDay - growth - seasonStart + 1))
                    readyDay++;
                obtainableSeeds = readyDay <= due ? BatchLimit : 0;
            }
            if (GatheredSeeds.Contains(seedId))
                obtainableSeeds = Math.Max(obtainableSeeds, 2);
            if (growth <= 0 || readyDay > due)
                obtainableSeeds = 0;

            if (season == Game1.season)
            {
                foreach (HoeDirt dirt in farm.terrainFeatures.Values.OfType<HoeDirt>())
                {
                    if (dirt.crop is not Crop planted || planted.dead.Value || planted.netSeedIndex.Value != seedId)
                        continue;
                    int phase = planted.currentPhase.Value;
                    int remaining = phase >= planted.phaseDays.Count - 1
                        ? (planted.fullyGrown.Value ? planted.dayOfCurrentPhase.Value : 0)
                        : Math.Max(0, planted.phaseDays.Skip(phase).Take(planted.phaseDays.Count - phase - 1).Sum() - planted.dayOfCurrentPhase.Value);
                    if (today + remaining <= due)
                    {
                        readyDay = obtainableSeeds > 0 ? Math.Max(readyDay, today + remaining) : today + remaining;
                        obtainableSeeds++;
                    }
                }
            }
            int quantity = Math.Min(BatchLimit, stored + Math.Min(BatchLimit, obtainableSeeds) * Math.Clamp(crop.HarvestMinStack, 1, BatchLimit));
            if (quantity > 0)
                yield return new Source(item, Kind.Crop, stored >= quantity ? today : Math.Max(today, readyDay), quantity);
        }
    }

    private HashSet<string> GetShopSeeds(WorldDate date)
    {
        int key = date.TotalDays - date.DayOfMonth;
        if (shopSeeds.TryGetValue(key, out HashSet<string>? cached))
            return cached;

        var result = new HashSet<string>(StringComparer.Ordinal);
        var shops = DataLoader.Shops(Game1.content);
        var context = new ItemQueryContext(farm, Game1.player, Utility.CreateRandom(Game1.uniqueIDForThisGame, key), "procurement seed sources");
        foreach (string shopId in SeedShops)
        {
            if (!shops.TryGetValue(shopId, out var shop))
                continue;
            foreach (var entry in shop.Items)
            {
                if (entry.IsRecipe || entry.TradeItemId is not null || entry.AvailableStock >= 0
                    || (!includeCornucopia && IsCornucopia(entry.Id))
                    || !MatchesShopDate(entry.Condition, date))
                    continue;
                if (entry.ItemId == "ALL_ITEMS (O)" && !IsCornucopia(entry.Id))
                    continue;
                foreach (var row in ItemQueryResolver.TryResolve(entry, context, ItemQuerySearchMode.All))
                {
                    if (row.Item is Object { Category: Object.SeedsCategory } seed && (Allowed(seed) || GardenProcessing.Seeds.Contains(seed.QualifiedItemId)))
                        result.Add(seed.QualifiedItemId);
                }
            }
        }
        return shopSeeds[key] = result;
    }

    private bool MatchesShopDate(string? condition, WorldDate date)
    {
        if (string.IsNullOrEmpty(condition))
            return true;
        foreach (string check in GameStateQuery.SplitRaw(condition))
        {
            string[] args = ArgUtility.SplitBySpaceQuoteAware(check);
            bool negate = args[0].StartsWith('!');
            bool? match = args[0].TrimStart('!') switch
            {
                "SEASON" => args.Skip(1).Any(arg => arg.Equals(((Season)date.SeasonIndex).ToString(), StringComparison.OrdinalIgnoreCase)),
                "YEAR" when int.TryParse(ArgUtility.Get(args, 1), out int min) =>
                    date.Year >= min && (!int.TryParse(ArgUtility.Get(args, 2), out int max) || date.Year <= max),
                "DAY_OF_MONTH" or "DAY_OF_WEEK" or "DAYS_PLAYED" => null,
                _ => null
            };
            bool dateLimited = args[0].TrimStart('!') is "DAY_OF_MONTH" or "DAY_OF_WEEK" or "DAYS_PLAYED";
            if (dateLimited || (match is bool value ? value == negate : !GameStateQuery.CheckConditions(check, farm, Game1.player)))
                return false;
        }
        return true;
    }

    private IEnumerable<Source> GetAnimalProducts(Season season, int due)
    {
        var products = new Dictionary<string, (int Quantity, int Wait)>(StringComparer.Ordinal);
        IEnumerable<FarmAnimal> animals = farm.Animals.Values.Concat(farm.buildings.Select(building => building.GetIndoors())
            .OfType<AnimalHouse>().SelectMany(house => house.Animals.Values)).Distinct();
        foreach (FarmAnimal animal in animals)
        {
            if (!animal.isAdult() || animal.GetAnimalData() is not FarmAnimalData data
                || (season == Season.Winter && data.HarvestType == FarmAnimalHarvestType.DigUp))
                continue;
            int start = Math.Max(today + 1, due - 6);
            int frequency = Math.Max(1, data.DaysToProduce);
            int count = (due - start + 1) / frequency;
            if (count == 0)
                continue;
            foreach (FarmAnimalProduce produce in data.ProduceItemIds ?? Enumerable.Empty<FarmAnimalProduce>())
            {
                if (produce.MinimumFriendship > animal.friendshipTowardFarmer.Value
                    || !GameStateQuery.CheckConditions(produce.Condition, farm, Game1.player))
                    continue;
                if (ItemRegistry.QualifyItemId(produce.ItemId) is string id)
                {
                    var current = products.GetValueOrDefault(id);
                    products[id] = (current.Quantity + count, current.Wait == 0 ? frequency : Math.Min(current.Wait, frequency));
                }
            }
        }
        foreach ((string id, var production) in products)
        {
            if (ItemRegistry.Create(id, allowNull: true) is not Object item || !Allowed(item))
                continue;
            int stored = stock.GetValueOrDefault(id);
            int ready = stored > 0 ? today : Math.Min(due, Math.Max(today + 1, due - 6) + production.Wait - 1);
            yield return new Source(item, Kind.Animal, ready, Math.Min(BatchLimit, stored + production.Quantity));
        }
    }

    private static Object? CreateOutput(MachineItemOutput entry, Object input)
    {
        if (entry.OutputMethod is not null || entry.ItemId is not string query)
            return null;
        string[] parts = ArgUtility.SplitBySpace(query);
        if (parts.Length == 3 && parts[0] == "FLAVORED_ITEM" && parts[2] == "DROP_IN_ID"
            && Utility.TryParseEnum(parts[1], out Object.PreserveType preserve))
            return ItemRegistry.GetObjectTypeDefinition().CreateFlavoredItem(preserve, input);
        if (parts.Length != 1 || ItemRegistry.Create(query, allowNull: true) is not Object result || result.bigCraftable.Value)
            return null;
        if (entry.PreserveId == "DROP_IN")
            result.preservedParentSheetIndex.Value = input.ItemId;
        return result;
    }

    internal static string NormalizeAnimal(string id) => id == "(O)438" ? "(O)436" : MarketShopping.NormalizeItemId(id);

    private bool Allowed(Object item)
    {
        if (IsCornucopia(item.ItemId) || (item.GetPreservedItemId() is string flavor && IsCornucopia(flavor)))
            return includeCornucopia;
        if (item.ItemId.StartsWith(Jiangnan.Prefix, StringComparison.Ordinal))
            return CommerceBoard.JiangnanUnlocked() && item.ItemId[Jiangnan.Prefix.Length..] is
                "WaterChestnut" or "Watershield" or "GorgonNut" or "Arrowhead" or "WaterCelery";
        return VanillaItems.Value.Contains(item.ItemId);
    }

    private static HashSet<string> ReadVanillaItems()
    {
        // Use the base asset for membership and the patched game data for availability and production rules.
        using var content = new ContentManager(Game1.content.ServiceProvider, Game1.content.RootDirectory);
        return content.Load<Dictionary<string, ObjectData>>("Data/Objects").Keys.ToHashSet(StringComparer.Ordinal);
    }

    internal static bool IsCornucopia(string id) => id.Contains("Cornucopia", StringComparison.OrdinalIgnoreCase);
}
