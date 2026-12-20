using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using StardewValley;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class KitchenQueue
{
    internal const string Key = "tsxwslk.CommerceMod/KitchenQueue";
    internal const int Minutes = 10;
    internal const int Capacity = 99;
    internal sealed record Batch(string Output, int Yield, int Times);
    public List<Batch> Jobs { get; init; } = new();
    public Dictionary<string, int> Ready { get; init; } = new();
    public int Progress { get; set; }
    internal int Space => Capacity - Jobs.Sum(j => j.Yield * j.Times) - Ready.Values.Sum();
    internal int Remaining => Jobs.Sum(j => j.Times) * Minutes - Progress;

    internal static KitchenQueue Read(Object stove) => stove.modData.TryGetValue(Key, out string data)
        ? JsonSerializer.Deserialize<KitchenQueue>(data)! : new();

    private void Save(Object stove)
    {
        stove.showNextIndex.Value = Jobs.Count > 0;
        if (Jobs.Count == 0 && Ready.Count == 0)
            stove.modData.Remove(Key);
        else
            stove.modData[Key] = JsonSerializer.Serialize(this);
    }

    internal void Append(Object stove, string id, int yield, int times)
    {
        if (Jobs.LastOrDefault() is Batch last && last.Output == id && last.Yield == yield)
            Jobs[^1] = last with { Times = last.Times + times };
        else
            Jobs.Add(new Batch(id, yield, times));
        Save(stove);
    }

    internal void Advance(Object stove, int minutes)
    {
        Progress += minutes;
        bool cooked = false;
        while (Jobs.Count > 0 && Progress >= Minutes)
        {
            Batch job = Jobs[0];
            int times = Math.Min(Progress / Minutes, job.Times);
            Progress -= times * Minutes;
            Ready[job.Output] = Ready.GetValueOrDefault(job.Output) + times * job.Yield;
            if (times == job.Times) Jobs.RemoveAt(0);
            else Jobs[0] = job with { Times = job.Times - times };
            for (int i = 0; i < times; i++)
                Game1.MasterPlayer.cookedRecipe(ItemRegistry.GetDataOrErrorItem(job.Output).ItemId);
            cooked = true;
        }
        if (Jobs.Count == 0)
            Progress = 0;
        if (Ready.Count > 0)
        {
            var chests = FarmRestaurant.Chests(stove.Location)
                .Where(c => FarmRestaurant.IsPrepChest(c) && !c.GetMutex().IsLocked()).ToArray();
            Transfer(item =>
            {
                foreach (var chest in chests)
                    if (chest.addItem(item) == null)
                        return true;
                return false;
            });
        }
        Save(stove);
        if (cooked)
            Game1.stats.checkForCookingAchievements();
    }

    // Transfer one serving at a time so even a partially filled stack or a full backpack
    // leaves exactly the undelivered balance on this stove, with no extra ingredient cost.
    private void Transfer(Func<Object, bool> deposit)
    {
        foreach (string id in Ready.Keys.ToArray())
        {
            if (ItemRegistry.GetData(id) == null)
                continue;
            while (Ready[id] > 0 && deposit(ItemRegistry.Create<Object>(id)))
                Ready[id]--;
            if (Ready[id] == 0)
                Ready.Remove(id);
        }
    }

    internal void Collect(Object stove, Farmer player)
    {
        Transfer(item => player.couldInventoryAcceptThisItem(item) && player.addItemToInventoryBool(item));
        Save(stove);
    }
}
