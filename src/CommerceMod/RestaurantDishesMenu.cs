using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.ItemTypeDefinitions;
using StardewValley.Menus;

namespace CommerceMod;

internal sealed class RestaurantDishesMenu : IClickableMenu
{
    private const int Margin = 24;
    private const int Gap = 8;
    private const int CellSize = 112;
    private const int Header = 100;
    private const int Footer = 60;
    private const int MaxColumns = 8;
    private const int MaxRows = 5;
    private static readonly Color ListedColor = new(204, 233, 166);
    private static readonly Color HoverColor = new(255, 237, 179);

    private sealed record Dish(ParsedItemData Item, int Stock, string? Quote);

    private readonly GameLocation room;
    private readonly ITranslationHelper translation;
    private readonly Action back;
    private readonly bool bar;
    private readonly Dish[] dishes;
    private readonly List<ClickableComponent> slots = new();
    private readonly ClickableComponent backButton = Component(-10);
    private readonly ClickableComponent previousButton = Component(-11);
    private readonly ClickableComponent nextButton = Component(-12);
    private int page;
    private int pageSize;
    private int pageCount;

    internal RestaurantDishesMenu(GameLocation room, ITranslationHelper translation, Action back)
    {
        this.room = room;
        this.translation = translation;
        this.back = back;
        bar = FarmRestaurant.IsBar(room.ParentBuilding);
        dishes = FarmRestaurant.PrepStock(room).Where(item => item.Stack > 0)
            .GroupBy(item => item.QualifiedItemId)
            .Where(group => FarmRestaurant.CanServe(room, group.Key))
            .Select(group => new Dish(ItemRegistry.GetDataOrErrorItem(group.Key), group.Sum(item => item.Stack),
                bar ? null : DishQuote(group)))
            .OrderBy(dish => dish.Item.DisplayName, StringComparer.CurrentCulture)
            .ThenBy(dish => dish.Item.QualifiedItemId, StringComparer.Ordinal)
            .ToArray();
        Layout();
        Game1.mouseCursorTransparency = 1f;
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    private string DishQuote(IGrouping<string, StardewValley.Object> stock)
    {
        // A single menu slot may draw from multiple qualities across prep chests.
        int percent = MarketPrice.GetPercent(GardenProcessing.MarketId(stock.First()));
        int[] prices = stock.Select(MarketPrice.GetSalePrice).ToArray();
        int low = prices.Min(), high = prices.Max();
        string price = low == high ? low.ToString() : $"{low}–{high}";
        return translation.Get("restaurant.dish-price", new { percent, price });
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.65f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        int center = xPositionOnScreen + width / 2;
        SpriteText.drawStringHorizontallyCenteredAt(b, translation.Get(bar ? "services.bar-drinks" : "services.restaurant-dishes"),
            center, yPositionOnScreen + 16);
        string venue = bar ? "bar" : "restaurant";
        DrawText(b, translation.Get($"{venue}.dishes-{(dishes.Length == 0 ? "empty" : "hint")}"),
            center, yPositionOnScreen + 69, width - 2 * Margin, Game1.textColor);

        Point cursor = Game1.getMousePosition(ui_scale: true);
        string? tooltip = null;
        foreach (ClickableComponent slot in slots)
        {
            Dish dish = dishes[slot.myID];
            Rectangle box = slot.bounds;
            bool listed = FarmRestaurant.IsListed(room, dish.Item.QualifiedItemId);
            bool hovered = box.Contains(cursor);
            Color tint = listed ? ListedColor : Color.White;
            DrawFrame(b, box, hovered ? Color.Lerp(tint, HoverColor, 0.65f) : tint);
            b.Draw(dish.Item.GetTexture(), new Rectangle(box.Center.X - 24, box.Top + 7, 48, 48),
                dish.Item.GetSourceRect(), Color.White);
            DrawText(b, dish.Item.DisplayName, box.Center.X, box.Top + 68, box.Width - 12, Game1.textColor);
            string status = translation.Get(listed ? "restaurant.dish-listed" : "restaurant.dish-unlisted", new { stock = dish.Stock });
            DrawText(b, status, box.Center.X, box.Top + 92, box.Width - 12, Game1.textColor * 0.8f);
            if (hovered || (Game1.options.gamepadControls && currentlySnappedComponent == slot))
            {
                if (dish.Quote is not null)
                    tooltip = dish.Item.DisplayName + "\n" + dish.Quote;
                else if (Game1.smallFont.MeasureString(dish.Item.DisplayName).X > CellSize - 12)
                    tooltip = dish.Item.DisplayName;
            }
        }

        DrawButton(b, backButton, "services.back", true, cursor);
        if (pageCount > 1)
        {
            DrawButton(b, previousButton, "services.previous-page", page > 0, cursor);
            DrawButton(b, nextButton, "services.next-page", page + 1 < pageCount, cursor);
            DrawText(b, $"{page + 1}/{pageCount}", (previousButton.bounds.Right + nextButton.bounds.Left) / 2,
                nextButton.bounds.Center.Y, 56, Game1.textColor);
        }
        upperRightCloseButton.draw(b);
        if (tooltip is not null)
            drawHoverText(b, tooltip, Game1.smallFont);
        drawMouse(b);
    }

    private static void DrawFrame(SpriteBatch b, Rectangle bounds, Color tint) => drawTextureBox(b, Game1.menuTexture,
        new Rectangle(0, 256, 60, 60), bounds.X, bounds.Y, bounds.Width, bounds.Height, tint, 0.55f, drawShadow: false);

    private static void DrawText(SpriteBatch b, string text, int x, int y, int maximumWidth, Color color)
    {
        Vector2 size = Game1.smallFont.MeasureString(text);
        float scale = Math.Min(0.9f, maximumWidth / Math.Max(1f, size.X));
        b.DrawString(Game1.smallFont, text, new Vector2(x, y), color, 0f, size / 2, scale, SpriteEffects.None, 1f);
    }

    private void DrawButton(SpriteBatch b, ClickableComponent button, string key, bool enabled, Point cursor)
    {
        Rectangle box = button.bounds;
        DrawFrame(b, box, enabled && box.Contains(cursor) ? HoverColor : Color.White);
        DrawText(b, translation.Get(key), box.Center.X, box.Center.Y, box.Width - 12, Game1.textColor * (enabled ? 1f : 0.45f));
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        ClickableComponent? slot = slots.Find(entry => entry.containsPoint(x, y));
        if (slot is not null && FarmRestaurant.CurrentRoom() == room)
        {
            FarmRestaurant.ToggleDish(room, dishes[slot.myID].Item.QualifiedItemId);
            Game1.playSound("smallSelect");
        }
        else if (backButton.containsPoint(x, y))
            back();
        else if (pageCount > 1 && previousButton.containsPoint(x, y))
            ChangePage(-1);
        else if (pageCount > 1 && nextButton.containsPoint(x, y))
            ChangePage(1);
        else
            base.receiveLeftClick(x, y, playSound);
    }

    public override void receiveScrollWheelAction(int direction)
    {
        if (direction != 0)
            ChangePage(direction > 0 ? -1 : 1);
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
            back();
        else
            base.receiveKeyPress(key);
    }

    public override void receiveGamePadButton(Buttons button)
    {
        if (button == Buttons.LeftShoulder)
            ChangePage(-1);
        else if (button == Buttons.RightShoulder)
            ChangePage(1);
        else
            base.receiveGamePadButton(button);
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Layout();

    public override void snapToDefaultClickableComponent()
    {
        currentlySnappedComponent = slots.Count > 0 ? slots[0] : backButton;
        snapCursorToCurrentSnappedComponent();
    }

    private void ChangePage(int offset)
    {
        int next = Math.Clamp(page + offset, 0, pageCount - 1);
        if (next == page)
            return;
        page = next;
        Layout();
        Game1.playSound("shwip");
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    private void Layout()
    {
        int first = page * pageSize;
        int columns = Math.Clamp((Game1.uiViewport.Width - 4 * Margin + Gap) / (CellSize + Gap), 1, MaxColumns);
        int rows = Math.Clamp((Game1.uiViewport.Height - Header - Footer - 2 * Margin + Gap) / (CellSize + Gap), 1, MaxRows);
        pageSize = columns * rows;
        pageCount = Math.Max(1, (dishes.Length + pageSize - 1) / pageSize);
        page = Math.Clamp(first / pageSize, 0, pageCount - 1);

        int visibleRows = Math.Max(1, Math.Min(rows, (dishes.Length + columns - 1) / columns));
        int gridWidth = columns * (CellSize + Gap) - Gap;
        width = Math.Max(gridWidth + 2 * Margin, Math.Min(480, Game1.uiViewport.Width));
        height = Header + visibleRows * (CellSize + Gap) - Gap + Footer;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        initializeUpperRightCloseButton();

        int gridLeft = xPositionOnScreen + (width - gridWidth) / 2;
        slots.Clear();
        for (int i = 0; i < pageSize && page * pageSize + i < dishes.Length; i++)
        {
            var slot = Component(page * pageSize + i);
            slot.bounds = new Rectangle(gridLeft + i % columns * (CellSize + Gap),
                yPositionOnScreen + Header + i / columns * (CellSize + Gap), CellSize, CellSize);
            slots.Add(slot);
        }

        const int buttonWidth = 88;
        int footerY = yPositionOnScreen + height - 49;
        int right = xPositionOnScreen + width - Margin;
        backButton.bounds = new Rectangle(xPositionOnScreen + Margin, footerY, buttonWidth, 38);
        nextButton.bounds = new Rectangle(right - buttonWidth, footerY, buttonWidth, 38);
        previousButton.bounds = new Rectangle(right - 2 * buttonWidth - 54, footerY, buttonWidth, 38);
        populateClickableComponentList();
        if (currentlySnappedComponent is not null)
            currentlySnappedComponent = allClickableComponents.Find(component => component.myID == currentlySnappedComponent.myID) ?? backButton;
    }

    public override void populateClickableComponentList()
    {
        allClickableComponents = new List<ClickableComponent>(slots) { backButton };
        if (page > 0)
            allClickableComponents.Add(previousButton);
        if (page + 1 < pageCount)
            allClickableComponents.Add(nextButton);
    }

    private static ClickableComponent Component(int id) => new(Rectangle.Empty, "")
    {
        myID = id,
        upNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        downNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        leftNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        rightNeighborID = ClickableComponent.SNAP_AUTOMATIC
    };
}
