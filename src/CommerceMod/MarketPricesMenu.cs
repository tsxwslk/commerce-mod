using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class MarketPricesMenu : IClickableMenu
{
    private const int Margin = 24;
    private const int Gap = 10;
    private const int Header = 60;
    private const int Footer = 64;
    private const int CardHeight = 136;
    private const int MinimumCardWidth = 240;
    private static readonly Color Rise = new(37, 100, 48);
    private static readonly Color Fall = new(151, 44, 35);

    internal sealed record Card(Object Icon, string Names, int Change, QualityPrices[] Qualities);
    internal sealed record QualityPrices(int Quality, string BasePrice, string SalePrice);

    private readonly Card[] cards;
    private readonly ITranslationHelper translation;
    private readonly Action back;
    private readonly List<ClickableComponent> cardSlots = new();
    private readonly ClickableComponent backButton = CreateComponent(-10);
    private readonly ClickableComponent previousButton = CreateComponent(-11);
    private readonly ClickableComponent nextButton = CreateComponent(-12);
    private int perPage;
    private int page;
    private int pageCount;

    internal MarketPricesMenu(Card[] cards, ITranslationHelper translation, Action back)
    {
        this.cards = cards;
        this.translation = translation;
        this.back = back;
        Layout();
        Game1.mouseCursorTransparency = 1f;
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    public override void draw(SpriteBatch b)
    {
        var viewport = new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height);
        b.Draw(Game1.staminaRect, viewport, Color.Black * 0.65f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        SpriteText.drawStringHorizontallyCenteredAt(b, translation.Get("services.market-prices"), xPositionOnScreen + width / 2, yPositionOnScreen + 16);

        Point cursor = Game1.getMousePosition(ui_scale: true);
        string? hoveredNames = null;
        foreach (ClickableComponent slot in cardSlots)
        {
            Card card = cards[slot.myID];
            bool hovered = slot.bounds.Contains(cursor);
            DrawCard(b, slot.bounds, card, hovered);
            var iconBounds = new Rectangle(slot.bounds.Center.X - 28, slot.bounds.Top + 3, 56, 56);
            bool focused = Game1.options.gamepadControls && Game1.options.SnappyMenus && currentlySnappedComponent == slot;
            if (iconBounds.Contains(cursor) || focused)
                hoveredNames = card.Names;
        }

        if (cards.Length == 0)
        {
            string hint = Game1.parseText(translation.Get("market-prices.empty"), Game1.smallFont, width - 2 * Margin);
            b.DrawString(Game1.smallFont, hint, new Vector2(xPositionOnScreen + Margin, yPositionOnScreen + Header + 24), Game1.textColor);
        }

        DrawButton(b, backButton, "services.back", enabled: true, cursor);
        if (pageCount > 1)
        {
            DrawButton(b, previousButton, "services.previous-page", page > 0, cursor);
            DrawText(b, $"{page + 1} / {pageCount}", (previousButton.bounds.Right + nextButton.bounds.Left) / 2,
                backButton.bounds.Center.Y, nextButton.bounds.Left - previousButton.bounds.Right - 4, Game1.textColor);
            DrawButton(b, nextButton, "services.next-page", page + 1 < pageCount, cursor);
        }
        upperRightCloseButton.draw(b);
        if (hoveredNames is not null)
            drawHoverText(b, hoveredNames, Game1.smallFont);
        drawMouse(b);
    }

    private void DrawCard(SpriteBatch b, Rectangle box, Card card, bool hovered)
    {
        DrawFrame(b, box, hovered ? new Color(255, 237, 179) : Color.White);
        card.Icon.drawInMenu(b, new Vector2(box.Center.X - 32, box.Top - 1), 0.7f, 1f, 0.9f, StackDrawType.Hide, Color.White, drawShadow: false);
        DrawText(b, card.Change.ToString("+0;-0;0") + "%", box.Right - 36, box.Top + 22, 58,
            card.Change > 0 ? Rise : card.Change < 0 ? Fall : Game1.textColor);

        int labelWidth = Math.Min(62, box.Width / 4);
        int pricesX = box.Left + labelWidth + 8;
        int priceWidth = (box.Right - 10 - pricesX) / card.Qualities.Length;
        DrawText(b, translation.Get("market-prices.base"), box.Left + labelWidth / 2 + 7, box.Top + 91, labelWidth, Game1.textColor * 0.8f);
        DrawText(b, translation.Get("market-prices.today"), box.Left + labelWidth / 2 + 7, box.Top + 115, labelWidth, Game1.textColor);

        for (int i = 0; i < card.Qualities.Length; i++)
        {
            QualityPrices prices = card.Qualities[i];
            int center = pricesX + i * priceWidth + priceWidth / 2;
            Rectangle? star = prices.Quality switch
            {
                1 => new Rectangle(338, 400, 8, 8),
                2 => new Rectangle(346, 400, 8, 8),
                4 => new Rectangle(346, 392, 8, 8),
                _ => null
            };
            if (star is Rectangle source)
                b.Draw(Game1.mouseCursors, new Rectangle(center - 8, box.Top + 60, 16, 16), source, Color.White);
            else
                DrawText(b, translation.Get($"market-retail.quality-{prices.Quality}"), center, box.Top + 68, priceWidth - 3, Game1.textColor);

            DrawText(b, prices.BasePrice, center, box.Top + 91, priceWidth - 3, Game1.textColor * 0.8f);
            DrawText(b, prices.SalePrice, center, box.Top + 115, priceWidth - 3, Game1.textColor);
        }
    }

    private void DrawButton(SpriteBatch b, ClickableComponent button, string label, bool enabled, Point cursor)
    {
        Rectangle box = button.bounds;
        DrawFrame(b, box, enabled && box.Contains(cursor) ? new Color(255, 237, 179) : Color.White);
        DrawText(b, translation.Get(label), box.Center.X, box.Center.Y, box.Width - 14, Game1.textColor * (enabled ? 1f : 0.45f));
    }

    private static void DrawFrame(SpriteBatch b, Rectangle box, Color tint) => drawTextureBox(b, Game1.menuTexture,
        new Rectangle(0, 256, 60, 60), box.X, box.Y, box.Width, box.Height, tint, 0.55f, drawShadow: false);

    private static void DrawText(SpriteBatch b, string text, int x, int y, int maximumWidth, Color color)
    {
        Vector2 size = Game1.smallFont.MeasureString(text);
        float scale = Math.Clamp(maximumWidth / Math.Max(1f, size.X), 0f, 0.85f);
        b.DrawString(Game1.smallFont, text, new Vector2(x, y), color, 0f, size / 2, scale, SpriteEffects.None, 1f);
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (backButton.containsPoint(x, y))
            back();
        else if (page > 0 && previousButton.containsPoint(x, y))
            ChangePage(-1);
        else if (page + 1 < pageCount && nextButton.containsPoint(x, y))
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
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        Layout();
        if (Game1.options.SnappyMenus && Game1.options.gamepadControls)
        {
            if (currentlySnappedComponent is null)
                snapToDefaultClickableComponent();
            else
                snapCursorToCurrentSnappedComponent();
        }
    }

    public override void populateClickableComponentList()
    {
        allClickableComponents = new List<ClickableComponent>(cardSlots) { backButton };
        if (page > 0)
            allClickableComponents.Add(previousButton);
        if (page + 1 < pageCount)
            allClickableComponents.Add(nextButton);
    }

    public override void snapToDefaultClickableComponent()
    {
        currentlySnappedComponent = cardSlots.Count > 0 ? cardSlots[0] : backButton;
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
        if (Game1.options.SnappyMenus && Game1.options.gamepadControls)
            snapToDefaultClickableComponent();
    }

    private void Layout()
    {
        int firstCard = page * perPage;
        width = Math.Min(1360, Game1.uiViewport.Width - 2 * Margin);
        int columns = Math.Max(1, (width - 2 * Margin + Gap) / (MinimumCardWidth + Gap));
        int rows = Math.Max(1, (Game1.uiViewport.Height - 2 * Margin - Header - Footer + Gap) / (CardHeight + Gap));
        int newPageSize = columns * rows;
        pageCount = Math.Max(1, (cards.Length + newPageSize - 1) / newPageSize);
        page = Math.Clamp(firstCard / newPageSize, 0, pageCount - 1);
        perPage = newPageSize;
        int displayedRows = Math.Max(1, Math.Min(rows, (cards.Length + columns - 1) / columns));
        height = Header + displayedRows * (CardHeight + Gap) - Gap + Footer;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        initializeUpperRightCloseButton();

        int cardWidth = (width - 2 * Margin - (columns - 1) * Gap) / columns;
        cardSlots.Clear();
        for (int i = 0; i < perPage && page * perPage + i < cards.Length; i++)
        {
            ClickableComponent slot = CreateComponent(page * perPage + i);
            slot.bounds = new Rectangle(xPositionOnScreen + Margin + i % columns * (cardWidth + Gap),
                yPositionOnScreen + Header + i / columns * (CardHeight + Gap), cardWidth, CardHeight);
            cardSlots.Add(slot);
        }

        int footerY = yPositionOnScreen + height - 51;
        int buttonWidth = Math.Min(120, (width - 2 * Margin - 50) / 4);
        backButton.bounds = new Rectangle(xPositionOnScreen + Margin, footerY, buttonWidth, 38);
        nextButton.bounds = new Rectangle(xPositionOnScreen + width - Margin - buttonWidth, footerY, buttonWidth, 38);
        previousButton.bounds = new Rectangle(nextButton.bounds.Left - buttonWidth - 56, footerY, buttonWidth, 38);
        int? focusedId = currentlySnappedComponent?.myID;
        populateClickableComponentList();
        currentlySnappedComponent = allClickableComponents.Find(component => component.myID == focusedId);
    }

    private static ClickableComponent CreateComponent(int id) => new(Rectangle.Empty, "")
    {
        myID = id,
        upNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        downNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        leftNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        rightNeighborID = ClickableComponent.SNAP_AUTOMATIC
    };
}
