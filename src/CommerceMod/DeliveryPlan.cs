using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;

namespace CommerceMod;

internal sealed record DeliveryGoods(string Id, int Count, string Name, Func<Item, bool> Accepts)
{
    internal IEnumerable<Item> Stacks => Game1.player.Items.Where(item => item is not null && Accepts(item));
    internal int Held => Stacks.Sum(item => item.Stack);
    internal string Progress => $"{Name} {Held}/{Count}";
}

internal sealed class DeliveryPlan
{
    internal sealed class Pick
    {
        internal readonly int Line;
        internal readonly Item Item;
        internal readonly int Quality;
        internal int Count;

        internal Pick(int line, Item item)
        {
            Line = line;
            Item = item;
            Quality = item.Quality;
        }
    }

    internal readonly List<Pick> Picks = new();
    private readonly DeliveryGoods[] goods;

    internal DeliveryPlan(DeliveryGoods[] goods)
    {
        this.goods = goods;
        for (int line = 0; line < goods.Length; line++)
            foreach (Item item in goods[line].Stacks.OrderBy(item => item.Quality))
                Picks.Add(new Pick(line, item));
        Reset();
    }

    internal int Remaining(int line) => goods[line].Count - Picks.Where(p => p.Line == line).Sum(p => p.Count);
    internal bool Ready => goods.Length > 0 && Enumerable.Range(0, goods.Length).All(line => Remaining(line) == 0);

    internal void Reset()
    {
        foreach (Pick pick in Picks)
            pick.Count = 0;
        foreach (Pick pick in Picks)
            Adjust(pick, pick.Item.Stack);
    }

    internal void Adjust(Pick pick, int change)
    {
        int allocated = Picks.Where(p => ReferenceEquals(p.Item, pick.Item)).Sum(p => p.Count);
        int free = Math.Min(Remaining(pick.Line), pick.Item.Stack - allocated);
        pick.Count += Math.Clamp(change, -pick.Count, Math.Max(0, free));
    }

    // Validate every line against the live order before touching any stack.
    internal bool Take(DeliveryGoods[] required)
    {
        if (!Ready || required.Length != goods.Length || required.Where((line, i) => line.Count != goods[i].Count).Any())
            return false;
        var totals = new Dictionary<Item, int>(ReferenceEqualityComparer.Instance);
        foreach (Pick pick in Picks.Where(p => p.Count > 0))
        {
            Item item = pick.Item;
            if (item.Quality != pick.Quality || !required[pick.Line].Accepts(item)
                || !Game1.player.Items.Any(current => ReferenceEquals(current, item)))
                return false;
            totals[item] = totals.GetValueOrDefault(item) + pick.Count;
            if (totals[item] > item.Stack)
                return false;
        }
        foreach ((Item item, int count) in totals)
            Game1.player.Items.Reduce(item, count);
        return true;
    }
}
