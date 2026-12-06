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
    internal static IReadOnlyList<string> Buyers { get; } = new[] { "Lewis", "Linus" };

    internal static bool IsShoppingDay() => !Utility.isFestivalDay() && !Utility.IsPassiveFestivalDay();

    private static readonly (int Category, string[] Items)[] LewisPreferences =
    {
        (Object.VegetableCategory, new[] { "(O)24", "(O)256", "(O)272", CommerceBoard.PakChoiId }),
        (Object.flowersCategory, new[] { "(O)591", "(O)593", "(O)595", CommerceBoard.BouquetId }),
        (Object.EggCategory, new[] { "(O)176" }),
        (Object.MilkCategory, new[] { "(O)184" }),
        (Object.artisanGoodsCategory, new[] { "(O)306", "(O)424" })
    };
    private static readonly (int Category, string[] Items)[] LinusPreferences =
    {
        (Object.GreensCategory, new[] { "(O)16", "(O)22", "(O)78" }),
        (Object.FruitsCategory, new[] { "(O)296", "(O)396", "(O)410" }),
        (Object.VegetableCategory, new[] { "(O)24", "(O)256", "(O)272", CommerceBoard.PakChoiId }),
        (Object.FishCategory, new[] { "(O)142", "(O)702" }),
        (Object.EggCategory, new[] { "(O)176" })
    };

    internal sealed record Wish(string ItemId, int Category, int Quantity, bool FollowUp = false);
    internal sealed record Purchase(Wish? Wish, int Quantity, bool Exact);
    internal IReadOnlyList<Wish> Wishes { get; }
    private readonly Dictionary<Wish, int> purchases = new();
    private readonly int desiredQuantity;
    internal bool HasBought { get; private set; }
    internal bool HasRemaining => Wishes.Any(wish => GetRemaining(wish) > 0);

    internal MarketShopping(string buyer, IReadOnlyList<Wish> followUps)
    {
        var preferences = buyer == "Lewis" ? LewisPreferences : LinusPreferences;
        string seed = FormattableString.Invariant($"{Game1.uniqueIDForThisGame}/{Game1.Date.TotalDays}/{buyer}");
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        int first = BinaryPrimitives.ReadUInt16LittleEndian(hash) % preferences.Length;
        int second = (first + 1 + hash[2] % (preferences.Length - 1)) % preferences.Length;
        desiredQuantity = 2 + hash[4] % 3;
        Wishes = followUps.Concat(new[]
        {
            PickWish(preferences[first], hash[5], desiredQuantity),
            PickWish(preferences[second], hash[6], desiredQuantity)
        }).GroupBy(wish => wish.Category).Select(group => group.First()).Take(2).ToArray();
    }

    private static Wish PickWish((int Category, string[] Items) preference, byte roll, int quantity)
    {
        string[] items = preference.Items.Where(id => ItemRegistry.GetData(id) is not null
            && (id != CommerceBoard.BouquetId || CommerceBoard.HasCompleted(Game1.getFarm()))
            && (id != CommerceBoard.PakChoiId || (Game1.season == Season.Spring && CommerceBoard.HasUnlockedPakChoi(Game1.getFarm())))).ToArray();
        return new Wish(items[roll % items.Length], preference.Category, quantity);
    }

    internal Purchase? ChoosePurchase(Object item, bool allowFallback)
    {
        Wish? exact = Wishes.FirstOrDefault(wish => Matches(wish.ItemId, item.QualifiedItemId));
        if (exact is not null)
            return GetRemaining(exact) > 0 ? new Purchase(exact, GetRemaining(exact), Exact: true) : null;

        Wish? sameCategory = Wishes.FirstOrDefault(wish => wish.Category == item.Category);
        if (sameCategory is not null)
            return GetRemaining(sameCategory) > 0 ? new Purchase(sameCategory, GetRemaining(sameCategory), Exact: false) : null;

        return allowFallback && !HasBought && HasRemaining ? new Purchase(null, desiredQuantity, Exact: false) : null;
    }

    internal (int Match, int Priority, int MissingQuantity) Rank(Purchase purchase, int available)
    {
        int priority = purchase.Wish == Wishes[0] ? 0 : 1;
        int match = purchase.Exact ? 0 : purchase.Wish is not null ? 1 : 2;
        return (match, priority, purchase.Quantity - available);
    }

    internal static string NormalizeItemId(string itemId) => itemId switch
    {
        "(O)174" or "(O)180" or "(O)182" => "(O)176",
        "(O)186" => "(O)184",
        _ => itemId
    };

    internal static bool Matches(string wish, string item) => NormalizeItemId(wish) == NormalizeItemId(item);

    private int GetRemaining(Wish wish) => wish.Quantity - purchases.GetValueOrDefault(wish);

    internal void RecordPurchase(Purchase purchase, int quantity)
    {
        HasBought = true;
        if (purchase.Wish is Wish wish)
            purchases[wish] = purchases.GetValueOrDefault(wish) + quantity;
    }
}
