using System;
using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Menus;

namespace CommerceMod;

internal sealed class PierreShop
{
    private enum Source { Vanilla, Cornucopia, Commerce }

    private static readonly PerScreen<PierreShop?> Current = new(() => null);
    private static readonly Action<ShopMenu> UpdateScrollBar = AccessTools.MethodDelegate<Action<ShopMenu>>(
        AccessTools.Method(typeof(ShopMenu), "setScrollBarToCurrentIndex"));

    private readonly ShopMenu shop;
    private readonly ITranslationHelper translation;
    private readonly TextBox search = new(null, null, Game1.smallFont, Game1.textColor) { Text = "", textLimit = 48, limitWidth = false };
    private readonly Rectangle[] tabs = new Rectangle[3];
    private readonly int[] matches = new int[3];
    private readonly string[] labels;
    private Rectangle bar, input, clear;
    private ClickableComponent? firstRow;
    private Rectangle[] originalRows = Array.Empty<Rectangle>();
    private Source selected;
    private string query = "";
    private List<ISalable>? visible;
    private int stockCount;

    internal static void Register(IModHelper helper, string modId)
    {
        helper.Events.Display.MenuChanged += (_, e) =>
        {
            Current.Value?.Close();
            Current.Value = e.NewMenu is ShopMenu { ShopId: "SeedShop" } shop
                ? new PierreShop(shop, helper.Translation) : null;
        };

        var harmony = new Harmony(modId);
        foreach (string method in new[] { nameof(ShopMenu.receiveLeftClick), nameof(ShopMenu.receiveRightClick) })
            harmony.Patch(AccessTools.Method(typeof(ShopMenu), method), prefix: new HarmonyMethod(typeof(PierreShop), nameof(Click)));
        harmony.Patch(AccessTools.Method(typeof(ShopMenu), nameof(ShopMenu.receiveKeyPress)),
            prefix: new HarmonyMethod(typeof(PierreShop), nameof(KeyPress)));
        harmony.Patch(AccessTools.Method(typeof(ShopMenu), nameof(ShopMenu.drawCurrency)),
            postfix: new HarmonyMethod(typeof(PierreShop), nameof(DrawBar)));
        harmony.Patch(AccessTools.Method(typeof(ShopMenu), nameof(ShopMenu.IsOutOfStock)),
            postfix: new HarmonyMethod(typeof(PierreShop), nameof(CheckEmpty)));
    }

    private PierreShop(ShopMenu menu, ITranslationHelper translation)
    {
        shop = menu;
        this.translation = translation;
        labels = new string[] { translation.Get("pierre.vanilla"), translation.Get("pierre.cornucopia"), translation.Get("pierre.commerce") };
        Layout();
        Filter();
    }

    private static Source Classify(string id)
    {
        if (id.Contains("tsxwslk.CommerceMod_", StringComparison.OrdinalIgnoreCase))
            return Source.Commerce;
        return ContractGoods.IsCornucopia(id) ? Source.Cornucopia : Source.Vanilla;
    }

    private void Close()
    {
        search.Selected = false;
        if (shop.forSale == visible)
            shop.forSale = new List<ISalable>(shop.itemPriceAndStock.Keys);
        if (shop.forSaleButtons.Count == originalRows.Length && shop.forSaleButtons[0] == firstRow)
        {
            for (int i = 0; i < originalRows.Length; i++)
                shop.forSaleButtons[i].bounds = originalRows[i];
        }
    }

    private void Refresh()
    {
        if (query != search.Text.Trim())
            Filter();
        else if (visible != shop.forSale || stockCount != shop.itemPriceAndStock.Count)
            Filter(resetScroll: false);
    }

    private void Filter(bool resetScroll = true)
    {
        query = search.Text.Trim();
        Array.Clear(matches);
        // The shop owns prices, limited stock and buybacks. Only replace its visible list.
        stockCount = shop.itemPriceAndStock.Count;
        visible = new List<ISalable>();
        foreach (ISalable item in shop.itemPriceAndStock.Keys)
        {
            if (query.Length > 0 && !item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !item.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            Source source = Classify(item.QualifiedItemId);
            matches[(int)source]++;
            if (source == selected)
                visible.Add(item);
        }
        shop.forSale = visible;
        shop.currentItemIndex = resetScroll ? 0 : Math.Clamp(shop.currentItemIndex, 0, Math.Max(0, visible.Count - shop.forSaleButtons.Count));
        shop.hoveredItem = null;
        shop.hoverText = shop.boldTitleText = "";
        shop.hoverPrice = -1;
        shop.updateSaleButtonNeighbors();
        UpdateScrollBar(shop);
    }

    private void Layout()
    {
        int x = Math.Max(6, shop.xPositionOnScreen + 16);
        int width = Math.Min(shop.xPositionOnScreen + shop.width - 64, Game1.uiViewport.Width - 10) - x;
        int top = Math.Max(0, shop.yPositionOnScreen - 52);
        int height = Math.Clamp(shop.yPositionOnScreen + 12 - top, 38, 50);
        Rectangle nextBar = new(x, top, width, height);
        var rows = shop.forSaleButtons;
        if (firstRow == rows[0] && bar == nextBar)
            return;
        if (firstRow != rows[0])
        {
            firstRow = rows[0];
            originalRows = rows.ConvertAll(row => row.bounds).ToArray();
        }
        bar = nextBar;
        // Share any overlap across the rows and keep the bottom edge above the inventory.
        int overlap = Math.Max(0, bar.Bottom + 4 - originalRows[0].Top);
        for (int i = 0; i < rows.Count; i++)
        {
            Rectangle row = originalRows[i];
            int shift = overlap * (rows.Count - i) / rows.Count;
            int nextShift = overlap * (rows.Count - i - 1) / rows.Count;
            row.Y += shift;
            row.Height -= shift - nextShift;
            rows[i].bounds = row;
        }
        int tabWidth = width / 5;
        for (int i = 0; i < tabs.Length; i++)
            tabs[i] = new Rectangle(x + i * tabWidth, top, tabWidth - 4, height);
        input = new Rectangle(x + 3 * tabWidth, top, width - 3 * tabWidth, height);
        clear = new Rectangle(input.Right - height, top, height, height);
        search.X = input.Left;
        search.Y = top;
        search.Width = input.Width - height;
        search.Height = height;
    }

    private static bool Click(ShopMenu __instance, int x, int y)
    {
        if (Current.Value is not { } ui || ui.shop != __instance)
            return true;
        ui.Layout();
        ui.Refresh();
        if (!ui.bar.Contains(x, y))
        {
            ui.search.Selected = false;
            return true;
        }
        if (ui.input.Contains(x, y))
        {
            if (ui.clear.Contains(x, y))
            {
                ui.search.Text = "";
                ui.Filter();
            }
            ui.search.Selected = true;
            return false;
        }
        ui.search.Selected = false;
        for (int i = 0; i < ui.tabs.Length; i++)
        {
            if (!ui.tabs[i].Contains(x, y))
                continue;
            ui.selected = (Source)i;
            ui.Filter();
            Game1.playSound("smallSelect");
            break;
        }
        return false;
    }

    private static bool KeyPress(ShopMenu __instance, Keys key)
    {
        if (Current.Value is not { } ui || ui.shop != __instance || !ui.search.Selected)
            return true;
        if (key is Keys.Enter or Keys.Escape)
            ui.search.Selected = false;
        return false;
    }

    private static void CheckEmpty(ShopMenu __instance, ref bool __result)
    {
        if (Current.Value?.shop == __instance && __instance.itemPriceAndStock.Count != 0)
            __result = false;
    }

    private static void DrawBar(ShopMenu __instance, SpriteBatch b)
    {
        if (Current.Value is not { } ui || ui.shop != __instance)
            return;
        ui.Layout();
        ui.Refresh();
        Point cursor = Game1.getMousePosition(ui_scale: true);
        for (int i = 0; i < ui.tabs.Length; i++)
        {
            Rectangle tab = ui.tabs[i];
            Color tint = i == (int)ui.selected ? new Color(255, 219, 120) : tab.Contains(cursor) ? Color.LightYellow : Color.White;
            Panel(b, tab, tint);
            Label(b, tab, $"{ui.labels[i]}  {ui.matches[i]}", Game1.textColor);
        }
        Panel(b, ui.input, ui.search.Selected ? Color.LightYellow : Color.White);
        Rectangle text = ui.input;
        text.Width -= ui.clear.Width;
        bool hint = !ui.search.Selected && ui.search.Text.Length == 0;
        string keyword = hint ? ui.translation.Get("pierre.search") : ui.search.Text;
        if (ui.search.Selected && Game1.currentGameTime.TotalGameTime.TotalMilliseconds % 1000 < 500)
            keyword += "|";
        Label(b, text, keyword, Game1.textColor * (hint ? 0.65f : 1f), alignLeft: true);
        if (ui.search.Text.Length > 0)
            Label(b, ui.clear, "×", ui.clear.Contains(cursor) ? Color.DarkRed : Game1.textColor);
        if (__instance.forSale.Count == 0 && __instance.itemPriceAndStock.Count > 0)
        {
            Rectangle area = __instance.forSaleButtons[0].bounds;
            area.Y += area.Height;
            Label(b, area, ui.translation.Get(ui.query.Length == 0 ? "pierre.empty" : "pierre.no-results"), Game1.textColor);
        }
    }

    private static void Panel(SpriteBatch b, Rectangle box, Color tint) =>
        IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60),
            box.X, box.Y, box.Width, box.Height, tint, 0.5f, false);

    private static void Label(SpriteBatch b, Rectangle box, string text, Color color, bool alignLeft = false)
    {
        Vector2 size = Game1.smallFont.MeasureString(text);
        float scale = Math.Min(1f, (box.Width - 22f) / Math.Max(1f, size.X));
        Vector2 position = new(alignLeft ? box.Left + 14 : box.Center.X, box.Center.Y);
        b.DrawString(Game1.smallFont, text, position, color, 0f, new Vector2(alignLeft ? 0 : size.X / 2, size.Y / 2), scale, SpriteEffects.None, 1f);
    }
}
