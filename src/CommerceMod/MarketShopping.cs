using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class MarketShopping
{
    internal static bool IsShoppingDay() => !Utility.isFestivalDay() && !Utility.IsPassiveFestivalDay();

    private static readonly (int Category, string[] Items)[] LewisPreferences =
    {
        (Object.VegetableCategory, new[] { "(O)24", "(O)256", "(O)272" }.Concat(CommerceBoard.SpringProduce).ToArray()),
        (Object.flowersCategory, new[] { "(O)591", "(O)593", "(O)595" }),
        (Object.EggCategory, new[] { "(O)176" }),
        (Object.MilkCategory, new[] { "(O)184" }),
        (Object.artisanGoodsCategory, new[] { "(O)306", "(O)424" })
    };
    private static readonly (int Category, string[] Items)[] LinusPreferences =
    {
        (Object.GreensCategory, new[] { "(O)16", "(O)22", "(O)78" }),
        (Object.FruitsCategory, new[] { "(O)296", "(O)396", "(O)410" }),
        (Object.VegetableCategory, new[] { "(O)24", "(O)256", "(O)272" }.Concat(CommerceBoard.SpringProduce).ToArray()),
        (Object.FishCategory, new[] { "(O)142", "(O)702" }),
        (Object.EggCategory, new[] { "(O)176" })
    };

    private static readonly (int Category, string[] Items)[] ResidentPreferences =
    {
        (Object.VegetableCategory, new[] { "(O)24", "(O)190", "(O)256", "(O)272", "(O)280" }.Concat(CommerceBoard.SpringProduce)
            .Concat(Jiangnan.Vegetables.Select(id => Jiangnan.ObjectPrefix + id)).ToArray()),
        (Object.FruitsCategory, new[] { "(O)254", "(O)258", "(O)282", "(O)613", "(O)634", "(O)636", "(O)637", "(O)638" }
            .Concat(Jiangnan.Fruit.Select(id => Jiangnan.ObjectPrefix + id)).ToArray()),
        (Object.flowersCategory, new[] { "(O)591", "(O)593", "(O)595", "(O)597", Jiangnan.ObjectPrefix + "Osmanthus" }),
        (Object.GreensCategory, new[] { "(O)16", "(O)20", "(O)22", "(O)78", "(O)257" }
            .Concat(Jiangnan.Forage.Select(id => Jiangnan.ObjectPrefix + id)).ToArray()),
        (Object.FishCategory, new[] { "(O)129", "(O)136", "(O)142", "(O)701", "(O)702" }),
        (Object.EggCategory, new[] { "(O)176", "(O)442" }),
        (Object.MilkCategory, new[] { "(O)184", "(O)436" }),
        (Object.artisanGoodsCategory, new[] { "(O)306", "(O)340", "(O)424", "(O)426", "(O)428" }),
        (Object.CookingCategory, new[] { "(O)194", "(O)196", "(O)200", "(O)211", "(O)220", "(O)223", "(O)224", "(O)608" }),
        (Object.meatCategory, CommerceBoard.MarnieMeats)
    };

    internal sealed record Wish(string ItemId, int Category, int Quantity, bool FollowUp = false);
    internal sealed record Purchase(Wish? Wish, int Quantity, bool Exact, bool OffSeason = false);
    internal IReadOnlyList<Wish> Wishes { get; }
    private readonly Dictionary<Wish, int> purchases = new();
    private readonly int desiredQuantity;
    internal bool HasBought { get; private set; }
    internal bool HasRemaining => Wishes.Any(wish => GetRemaining(wish) > 0);

    internal MarketShopping(NPC buyer, IReadOnlyList<Wish> followUps)
    {
        string seed = FormattableString.Invariant($"{Game1.uniqueIDForThisGame}/{Game1.Date.TotalDays}/{buyer.Name}");
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        desiredQuantity = 2 + hash[4] % 3;
        IEnumerable<Wish> daily = buyer.Name switch
        {
            "Lewis" => PickOriginalWishes(LewisPreferences, hash),
            "Linus" => PickOriginalWishes(LinusPreferences, hash),
            _ => PickResidentWishes(buyer, hash)
        };
        if (GardenMarket.Today.Pick(buyer, BinaryPrimitives.ReadInt32LittleEndian(hash.AsSpan(8)), desiredQuantity) is Wish garden)
            daily = daily.Prepend(garden);
        Wishes = followUps.Concat(daily).GroupBy(wish => wish.Category).Select(group => group.First()).Take(2).ToArray();
    }

    private IEnumerable<Wish> PickOriginalWishes((int Category, string[] Items)[] preferences, byte[] hash)
    {
        int first = BinaryPrimitives.ReadUInt16LittleEndian(hash) % preferences.Length;
        int second = (first + 1 + hash[2] % (preferences.Length - 1)) % preferences.Length;
        return new[] { PickWish(preferences[first], hash[5], desiredQuantity), PickWish(preferences[second], hash[6], desiredQuantity) };
    }

    private IEnumerable<Wish> PickResidentWishes(NPC buyer, byte[] hash)
    {
        var random = new Random(BinaryPrimitives.ReadInt32LittleEndian(hash));
        return ResidentPreferences.SelectMany(preference => preference.Items.Where(IsAvailable)
            .Select(id => (preference.Category, Item: ItemRegistry.Create<Object>(id))))
            .Select(entry =>
            {
                double weight = buyer.getGiftTasteForThisItem(entry.Item) switch
                {
                    NPC.gift_taste_love => 8,
                    NPC.gift_taste_like => 4,
                    NPC.gift_taste_neutral => 2,
                    _ => 1
                };
                // Share the original three cuts' demand weight across the full range.
                if (entry.Category == Object.meatCategory)
                    weight *= 3.0 / CommerceBoard.MarnieMeats.Length;
                return (Wish: new Wish(entry.Item.QualifiedItemId, entry.Category, desiredQuantity),
                    Rank: -Math.Log(1 - random.NextDouble()) / weight);
            })
            .OrderBy(entry => entry.Rank).Select(entry => entry.Wish);
    }

    private static Wish PickWish((int Category, string[] Items) preference, byte roll, int quantity)
    {
        string[] items = preference.Items.Where(IsAvailable).ToArray();
        return new Wish(items[roll % items.Length], preference.Category, quantity);
    }

    private static bool IsAvailable(string id) => ItemRegistry.GetData(id) is not null
        && Jiangnan.InSeason(id)
        && (!CommerceBoard.SpringProduce.Contains(id) || (Game1.season == Season.Spring && CommerceBoard.SpringSeedsUnlocked()))
        && (!IsMarnieMeat(id) || CommerceBoard.HasMeatSupply(Game1.getFarm()));

    internal static bool IsMarnieMeat(string id) => CommerceBoard.MarnieMeats.Contains(id);

    internal Purchase? ChoosePurchase(Object item, bool allowFallback)
    {
        string marketId = GardenProcessing.MarketId(item);
        Wish? exact = Wishes.FirstOrDefault(wish => Matches(wish.ItemId, marketId));
        if (exact is not null)
            return GetRemaining(exact) > 0 ? new Purchase(exact, GetRemaining(exact), Exact: true) : null;

        int category = ShoppingCategory(item);
        Wish? sameCategory = Wishes.FirstOrDefault(wish => wish.Category == category);
        if (sameCategory is not null)
        {
            if (category is GardenMarket.DriedCategory or GardenMarket.OilCategory || GetRemaining(sameCategory) <= 0)
                return null;
            bool offSeason = category == GardenMarket.BouquetCategory && !GardenMarket.Today.SameSeason(sameCategory.ItemId, marketId);
            return new Purchase(sameCategory, GetRemaining(sameCategory), Exact: false, offSeason);
        }

        return allowFallback && !HasBought && HasRemaining ? new Purchase(null, desiredQuantity, Exact: false) : null;
    }

    internal (int Match, int Priority, int MissingQuantity) Rank(Purchase purchase, int available)
    {
        int priority = purchase.Wish == Wishes[0] ? 0 : 1;
        int match = purchase.Exact ? 0 : purchase.Wish is null ? 3 : purchase.OffSeason ? 2 : 1;
        return (match, priority, purchase.Quantity - available);
    }

    internal static int ShoppingCategory(Object item) => GardenMarket.Today.Category(GardenProcessing.MarketId(item)) ?? item.Category;

    internal static int? FollowUpCategory(string id)
    {
        if (GardenMarket.Today.Category(id) is int category)
            return category;
        if (id.Contains('|') || ItemRegistry.Create(id, allowNull: true) is not Object item)
            return null;
        return item.Category;
    }

    internal static string NormalizeItemId(string itemId) => itemId switch
    {
        "(O)174" or "(O)180" or "(O)182" => "(O)176",
        "(O)186" => "(O)184",
        _ => itemId
    };

    internal static bool Matches(string wish, string item) => NormalizeItemId(wish) == NormalizeItemId(item);

    internal int GetRemaining(Wish wish) => wish.Quantity - purchases.GetValueOrDefault(wish);

    internal void RecordPurchase(Purchase purchase, int quantity)
    {
        HasBought = true;
        if (purchase.Wish is Wish wish)
            purchases[wish] = purchases.GetValueOrDefault(wish) + quantity;
    }
}
