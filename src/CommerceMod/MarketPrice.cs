using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class MarketPrice
{
    internal readonly record struct Quote(int BasePrice, int SalePrice, int Percent);

    internal static Quote GetQuote(Object item)
    {
        // A save, date and item ID have one quote across every table and reload.
        string seed = FormattableString.Invariant($"{Game1.uniqueIDForThisGame}/{Game1.Date.TotalDays}/{item.QualifiedItemId}");
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        int percent = 50 + (int)(BinaryPrimitives.ReadUInt32LittleEndian(hash) % 101);
        int basePrice = MarketStock.GetPrice(item);
        int salePrice = (int)Math.Clamp((long)basePrice * percent / 100, 1, int.MaxValue);
        return new Quote(basePrice, salePrice, percent);
    }
}
