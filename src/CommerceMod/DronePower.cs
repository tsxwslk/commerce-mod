using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Inventories;
using StardewValley.Objects;
using Option = CommerceMod.CommerceServicesMenu.Option;

namespace CommerceMod;

internal static partial class CompanionDrone
{
    private const int Capacity = 1000;
    private const string EnergyKey = Prefix + "Energy";
    private const string Wood = "wood", Mine = "mine", Guard = "guard";
    // Ordered lowest first. Only explicitly deposited gems go in the building's native chest.
    private static readonly (string Id, int Value)[] Gems =
    {
        ("(O)68", 100), ("(O)66", 150), ("(O)62", 200), ("(O)70", 250),
        ("(O)64", 300), ("(O)60", 300), ("(O)72", 750)
    };

    private static int Energy(Building h) => int.TryParse(h.modData.GetValueOrDefault(EnergyKey), out int value)
        ? Math.Clamp(value, 0, Capacity) : Capacity;

    private static void SetEnergy(Building h, int value) => h.modData[EnergyKey] = Math.Clamp(value, 0, Capacity).ToString();
    private static bool Enabled(Building h, string ability) => h.modData.GetValueOrDefault(Prefix + ability) != "0";

    private static IEnumerable<Item> Stacks(IInventory items, string id) =>
        items.Where(item => item is StardewValley.Object { questItem.Value: false, Stack: > 0 } && item.QualifiedItemId == id).OrderBy(item => item.Quality);

    private static void RechargeOvernight(Building h)
    {
        if (h.GetBuildingChest("Gems") is not Chest chest || chest.GetMutex().IsLocked())
            return;
        int energy = Energy(h);
        foreach (var gem in Gems)
        {
            if (energy + gem.Value > Capacity)
                break;
            foreach (Item item in Stacks(chest.Items, gem.Id).ToArray())
            {
                int count = Math.Min(item.Stack, (Capacity - energy) / gem.Value);
                if (count == 0)
                    break;
                chest.Items.Reduce(item, count);
                energy += gem.Value * count;
            }
        }
        SetEnergy(h, energy);
    }

    private static bool Charge(Building h, string id, int expectedEnergy)
    {
        int value = Gems.FirstOrDefault(gem => gem.Id == id).Value;
        if (Hangar != h || Energy(h) != expectedEnergy || value == 0 || value + expectedEnergy > Capacity
            || Stacks(Game1.player.Items, id).FirstOrDefault() is not Item item)
            return false;
        Game1.player.Items.Reduce(item, 1);
        SetEnergy(h, expectedEnergy + value);
        return true;
    }

    private static bool Transfer(Building h, string id, bool deposit, int count)
    {
        if (Hangar != h || Game1.currentLocation != Game1.getFarm() || !Gems.Any(g => g.Id == id) || count < 1
            || h.GetBuildingChest("Gems") is not Chest chest || chest.GetMutex().IsLocked())
            return false;
        IInventory source = deposit ? Game1.player.Items : chest.Items;
        int moved = 0;
        foreach (Item stack in Stacks(source, id).ToArray())
        {
            int amount = Math.Min(count - moved, stack.Stack);
            Item copy = stack.getOne();
            copy.Stack = amount;
            Item? left = deposit ? chest.addItem(copy) : Game1.player.addItemToInventory(copy);
            int accepted = amount - (left?.Stack ?? 0);
            if (accepted > 0)
            {
                source.Reduce(stack, accepted);
                moved += accepted;
            }
            if (left != null || moved == count)
                break;
        }
        if (moved > 0)
            demolitionPermit = null;
        return moved == count;
    }

    internal static void Open(Building h, bool atHangar)
    {
        if (Hangar != h || h.GetBuildingChest("Gems") is not Chest chest)
            return;
        void Back() => Open(h, atHangar);
        Option Switch(string key)
        {
            bool enabled = Enabled(h, key);
            string detail = T(key + "-hint", new { radius = Radius, damage = GuardDamage, seconds = GuardInterval });
            return new Option(T(key), () =>
            {
                if (Hangar == h)
                {
                    h.modData[Prefix + key] = enabled ? "0" : "1";
                    if (key == Wood) markedTree = null;
                    if (key == Mine) markedStone = null;
                }
                Back();
            }, enabled ? new Color(197, 234, 170) : Color.White, Subtitle: $"{T(enabled ? "on" : "off")}  ·  {detail}");
        }
        var options = new List<Option>
        {
            new(T(Flying(h) ? "recall" : "launch"), () =>
            {
                ToggleFlight(h);
                Game1.exitActiveMenu();
                Game1.playSound("smallSelect");
            }, new Color(162, 222, 237)),
            new(T("charge"), () => OpenGems(h, false, Back)),
            Switch(Wood), Switch(Mine), Switch(Guard)
        };
        if (atHangar)
        {
            options.Add(new(T("store"), () => OpenGems(h, true, Back), Subtitle: T("reserve", new { count = chest.Items.OfType<Item>().Sum(i => i.Stack) })));
            bool safe = !Flying(h) && chest.isEmpty();
            options.Add(new(T("permit"), () => ConfirmRemoval(h, Back), Enabled: safe,
                Subtitle: !safe ? T("permit-hint") : demolitionPermit == h.id.Value ? T("permit-ready") : null));
        }
        Game1.activeClickableMenu = new CommerceServicesMenu(T("title"), text.Get("services.back"), null, options.ToArray(),
            drawBanner: (b, box) => DrawStatus(b, box, h));
    }

    private static void DrawStatus(SpriteBatch b, Rectangle box, Building h)
    {
        int energy = Energy(h);
        bool flying = Flying(h);
        float seconds = (float)Game1.currentGameTime.TotalGameTime.TotalSeconds;
        DrawSprite(b, new Vector2(box.Left + 58, box.Center.Y - 6 + (flying ? 4 * MathF.Sin(seconds * 4) : 0)),
            flying ? (int)(seconds * 18) % 4 : 0, 4, Color.White, 1);
        var bar = new Rectangle(box.Left + 128, box.Y + 46, box.Width - 148, 17);
        string label = T("status", new { status = T(!flying ? "docked" : energy == 0 ? "empty" : "flying"), power = T("power", new { value = energy }) });
        float scale = Math.Min(1f, bar.Width / Math.Max(1f, Game1.smallFont.MeasureString(label).X));
        b.DrawString(Game1.smallFont, label, new Vector2(bar.X, box.Y + 9), Game1.textColor, 0, Vector2.Zero, scale, SpriteEffects.None, 1);
        b.Draw(Game1.staminaRect, bar, new Color(86, 54, 51));
        bar.Inflate(-3, -3);
        bar.Width = bar.Width * energy / Capacity;
        if (bar.Width > 0)
            b.Draw(Game1.staminaRect, bar, energy <= 100 ? Color.OrangeRed : Color.Turquoise);
    }

    private static void ConfirmRemoval(Building h, Action back)
    {
        Game1.activeClickableMenu = new CommerceServicesMenu(T("permit"), T("cancel"), back,
            new[] { new Option(T("permit-yes"), () =>
            {
                if (h == Hangar && !Flying(h) && h.GetBuildingChest("Gems").isEmpty())
                    demolitionPermit = h.id.Value;
                back();
            }) }, T("permit-confirm"), fitDescription: true);
    }

    private static void OpenGems(Building h, bool store, Action back)
    {
        if (Hangar != h || h.GetBuildingChest("Gems") is not Chest chest)
            return;
        int before = Energy(h);
        string title = T(store ? "store" : "charge");
        void Reload() => OpenGems(h, store, back);
        void Finish(bool success)
        {
            if (success)
                Game1.playSound("coin");
            else
                Game1.showRedMessage(T("changed"));
            Reload();
        }

        var options = new List<Option>();
        foreach (var gem in Gems)
        {
            Item icon = ItemRegistry.Create(gem.Id);
            int bag = Stacks(Game1.player.Items, gem.Id).Sum(item => item.Stack);
            int stored = Stacks(chest.Items, gem.Id).Sum(item => item.Stack);
            int after = before + gem.Value;
            bool available = store ? bag + stored > 0 : bag > 0 && after <= Capacity;
            string counts = T("gem-count", new { bag, stored });
            void Select()
            {
                if (store)
                    OpenTransfer(h, icon, bag, stored, Reload, Finish);
                else
                    Game1.activeClickableMenu = new CommerceServicesMenu(title, T("cancel"), Reload,
                        new[] { new Option(T("yes"), () => Finish(Charge(h, gem.Id, before))) },
                        T("confirm", new { gem = icon.DisplayName, before, after }), fitDescription: true);
            }
            options.Add(new Option($"{icon.DisplayName}  +{gem.Value}", Select, Subtitle: counts, Enabled: available, Icon: icon));
        }
        string hint = T("power", new { value = before }) + "^" + T(store ? "store-help" : "charge-help");
        Game1.activeClickableMenu = new CommerceServicesMenu(title, text.Get("services.back"), back, options.ToArray(), hint, fitDescription: true);
    }

    private static void OpenTransfer(Building h, Item gem, int bag, int stored, Action back, Action<bool> finish)
    {
        var amounts = new List<Option>();
        foreach (bool deposit in new[] { true, false })
        {
            int max = deposit ? bag : stored;
            foreach (int count in new[] { 1, 10, max }.Distinct().Where(n => n > 0 && n <= max))
                amounts.Add(new Option(T(deposit ? "put" : "take", new { count }),
                    () => finish(Transfer(h, gem.QualifiedItemId, deposit, count))));
        }
        Game1.activeClickableMenu = new CommerceServicesMenu(gem.DisplayName, text.Get("services.back"), back,
            amounts.ToArray(), T("gem-count", new { bag, stored }));
    }
}
