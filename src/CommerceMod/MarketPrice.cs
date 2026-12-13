using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal static class MarketPrice
{
    internal static int GetPercent(string itemId)
    {
        // A save, date and item ID have one quote across every table and reload.
        string seed = FormattableString.Invariant($"{Game1.uniqueIDForThisGame}/{Game1.Date.TotalDays}/{itemId}");
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        return 50 + (int)(BinaryPrimitives.ReadUInt32LittleEndian(hash) % 101);
    }

    internal static int GetSalePrice(Object item) => GetSalePrice(MarketStock.GetPrice(item), GetPercent(GardenProcessing.MarketId(item)));

    internal static int GetSalePrice(int basePrice, int percent) => (int)Math.Clamp((long)basePrice * percent / 100, 1, int.MaxValue);
}
