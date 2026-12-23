using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;

namespace CommerceMod;

internal sealed class CommerceServicesMenu : IClickableMenu
{
    private const int Columns = 2;
    private const int Gap = 10;
    private const int Margin = 28;
    private const int Header = 68;
    private const int ButtonHeight = 64;
    private const int TabHeight = 48;

    internal sealed record Option(string Label, Action Select, Color? Tint = null, bool Completed = false,
        string? Subtitle = null, bool Enabled = true, Item? Icon = null);

    internal bool IsFarmStand { get; init; }
    private readonly Action<SpriteBatch, Rectangle>? drawBanner;
    private readonly string title;
    private readonly string? description;
    private readonly bool fitDescription;
    private string wrappedDescription = "";
    private float descriptionScale = 1f;
    private readonly Texture2D? portrait;
    private Rectangle portraitBounds;
    private int descriptionWidth;
    private readonly Option[] options;
    private readonly Action? back;
    private readonly List<ClickableComponent> buttons = new();
    private readonly Option[] tabs;
    private readonly int selectedTab;
    private readonly List<ClickableComponent> tabButtons = new();

    public CommerceServicesMenu(string title, string backLabel, Action? back, Option[] options, string? description = null,
        Texture2D? portrait = null, Option[]? tabs = null, int selectedTab = 0, bool fitDescription = false,
        Action<SpriteBatch, Rectangle>? drawBanner = null)
    {
        this.drawBanner = drawBanner;
        this.title = title;
        this.description = description;
        this.fitDescription = fitDescription;
        this.portrait = portrait;
        this.back = back;
        this.tabs = tabs ?? Array.Empty<Option>();
        this.selectedTab = selectedTab;
        this.options = back is null ? options : new List<Option>(options) { new(backLabel, back) }.ToArray();
        for (int i = 0; i < this.options.Length; i++)
        {
            buttons.Add(new ClickableComponent(Rectangle.Empty, this.options[i].Label)
            {
                myID = i,
                leftNeighborID = i % Columns == 0 ? -1 : i - 1,
                rightNeighborID = i % Columns == 0 && i + 1 < this.options.Length ? i + 1 : -1,
                upNeighborID = i >= Columns ? i - Columns : this.tabs.Length > 0 ? this.options.Length + selectedTab : -1,
                downNeighborID = i + Columns < this.options.Length ? i + Columns : -1
            });
        }
        for (int i = 0; i < this.tabs.Length; i++)
        {
            tabButtons.Add(new ClickableComponent(Rectangle.Empty, this.tabs[i].Label)
            {
                myID = this.options.Length + i,
                leftNeighborID = i > 0 ? this.options.Length + i - 1 : -1,
                rightNeighborID = i + 1 < this.tabs.Length ? this.options.Length + i + 1 : -1,
                downNeighborID = this.options.Length > 0 ? Math.Min(i, Math.Min(Columns, this.options.Length) - 1) : -1
            });
        }

        PositionButtons();
        initializeUpperRightCloseButton();
        allClickableComponents = new List<ClickableComponent>(buttons);
        allClickableComponents.AddRange(tabButtons);
        Game1.mouseCursorTransparency = 1f;
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.65f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        SpriteText.drawStringHorizontallyCenteredAt(b, title, xPositionOnScreen + width / 2, yPositionOnScreen + 16);
        if (fitDescription && description is not null)
            b.DrawString(Game1.smallFont, wrappedDescription, new Vector2(xPositionOnScreen + Margin, yPositionOnScreen + ContentStart),
                Game1.textColor, 0f, Vector2.Zero, descriptionScale, SpriteEffects.None, 0.88f);
        else if (description is not null)
            SpriteText.drawString(b, description, xPositionOnScreen + width - Margin - descriptionWidth,
                yPositionOnScreen + ContentStart, width: descriptionWidth);
        drawBanner?.Invoke(b, new Rectangle(xPositionOnScreen + Margin, yPositionOnScreen + ContentStart - 88, width - 2 * Margin, 88));
        if (portrait is not null)
            b.Draw(portrait, portraitBounds, Color.White);

        Point cursor = Game1.getMousePosition(ui_scale: true);
        for (int i = 0; i < tabButtons.Count; i++)
        {
            Rectangle box = tabButtons[i].bounds;
            Color fill = i == selectedTab ? new Color(255, 219, 133)
                : box.Contains(cursor) ? new Color(255, 238, 174) : Color.White;
            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), box.X, box.Y, box.Width, box.Height, fill, 0.55f, drawShadow: false);
            SpriteText.drawStringHorizontallyCenteredAt(b, tabButtons[i].name, box.Center.X, box.Y + 8);
        }
        foreach (ClickableComponent button in buttons)
        {
            Rectangle box = button.bounds;
            Option option = options[button.myID];
            Color? tint = option.Tint;
            Color fill = option.Enabled ? tint ?? Color.White : Color.LightGray;
            if (option.Enabled && box.Contains(cursor))
            {
                var highlight = new Color(255, 238, 174);
                fill = tint.HasValue ? Color.Lerp(fill, highlight, 0.35f) : highlight;
            }
            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), box.X, box.Y, box.Width, box.Height, fill, 0.55f, drawShadow: false);
            if (option.Icon is Item icon)
            {
                icon.drawInMenu(b, new Vector2(box.X + 4, box.Center.Y - 32), 0.75f, option.Enabled ? 1f : 0.55f,
                    1f, StackDrawType.Hide, Color.White, drawShadow: false);
                box.X += 60;
                box.Width -= 60;
            }
            int labelX = box.Center.X;
            if (option.Completed)
            {
                int size = Math.Clamp((int)(SpriteText.getHeightOfString(button.name) * 0.85f), 22, 36);
                int textWidth = SpriteText.getWidthOfString(button.name);
                const int spacing = 10;
                labelX += (size + spacing) / 2;
                DrawCheckMark(b, labelX - textWidth / 2 - spacing - size, box.Center.Y - size / 2, size);
            }
            if (option.Subtitle is string subtitle)
            {
                Color color = option.Enabled ? Game1.textColor : Game1.textColor * 0.65f;
                DrawOptionText(b, button.name, box, box.Y + 21, color);
                DrawOptionText(b, subtitle, box, box.Y + 44, color * 0.8f);
            }
            else
                SpriteText.drawStringHorizontallyCenteredAt(b, button.name, labelX, box.Y + 17);
        }

        upperRightCloseButton.draw(b);
        drawMouse(b);
    }

    private static void DrawOptionText(SpriteBatch batch, string text, Rectangle box, int y, Color color)
    {
        Vector2 size = Game1.smallFont.MeasureString(text);
        float scale = Math.Min(1f, (box.Width - 20f) / Math.Max(1f, size.X));
        batch.DrawString(Game1.smallFont, text, new Vector2(box.Center.X, y), color, 0f, size / 2,
            scale, SpriteEffects.None, 1f);
    }

    internal static void DrawCheckMark(SpriteBatch batch, int x, int y, int size)
    {
        var start = new Vector2(x + size * 0.12f, y + size * 0.54f);
        var corner = new Vector2(x + size * 0.40f, y + size * 0.87f);
        var end = new Vector2(x + size * 0.88f, y + size * 0.13f);
        DrawStroke(start, corner);
        DrawStroke(corner, end);

        void DrawStroke(Vector2 from, Vector2 to)
        {
            Vector2 stroke = to - from;
            batch.Draw(Game1.staminaRect, from, new Rectangle(0, 0, 1, 1), new Color(36, 113, 52),
                MathF.Atan2(stroke.Y, stroke.X), new Vector2(0, 0.5f),
                new Vector2(stroke.Length() + 1, Math.Max(3, size / 6)), SpriteEffects.None, 0f);
        }
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        for (int i = 0; i < tabButtons.Count; i++)
        {
            if (!tabButtons[i].containsPoint(x, y))
                continue;
            if (i != selectedTab)
                tabs[i].Select();
            return;
        }
        foreach (ClickableComponent button in buttons)
        {
            if (!button.containsPoint(x, y))
                continue;

            Option option = options[button.myID];
            if (option.Enabled)
                option.Select();
            return;
        }

        base.receiveLeftClick(x, y, playSound);
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape && back is not null)
            back();
        else if (key == Keys.Escape)
            exitThisMenu();
        else
            base.receiveKeyPress(key);
    }

    public override void snapToDefaultClickableComponent()
    {
        currentlySnappedComponent = tabButtons.Count > 0 ? tabButtons[selectedTab] : buttons.Count > 0 ? buttons[0] : null;
        if (currentlySnappedComponent is not null)
            snapCursorToCurrentSnappedComponent();
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        PositionButtons();
        initializeUpperRightCloseButton();
    }

    private int ContentStart => Header + (drawBanner is null ? 0 : 88) + (tabs.Length > 0 ? TabHeight + Gap : 0);

    private void PositionButtons()
    {
        width = Math.Max(240, Math.Min(fitDescription ? 1120 : 960, Game1.uiViewport.Width - 2 * Margin));
        int contentWidth = width - 2 * Margin;
        int portraitColumn = portrait is null ? 0 : Math.Min(212, contentWidth / 4);
        descriptionWidth = contentWidth - portraitColumn;
        int portraitHeight = 0;
        int portraitWidth = 0;
        if (portrait is not null)
        {
            float scale = Math.Min(1f, Math.Min((portraitColumn - Gap) / (float)portrait.Width,
                Game1.uiViewport.Height / 3f / portrait.Height));
            portraitWidth = (int)(portrait.Width * scale);
            portraitHeight = (int)(portrait.Height * scale);
        }
        int contentOffset = ContentStart;
        int buttonArea = Margin + (options.Length + Columns - 1) / Columns * (ButtonHeight + Gap) - Gap;
        int descriptionHeight = 0;
        if (description is not null)
        {
            if (fitDescription)
            {
                wrappedDescription = string.Join("\n", description.Split('^')
                    .Select(line => Game1.parseText(line, Game1.smallFont, descriptionWidth)));
                Vector2 size = Game1.smallFont.MeasureString(wrappedDescription);
                int availableHeight = Math.Max(1, Game1.uiViewport.Height - 2 * Gap - contentOffset - buttonArea - Gap);
                descriptionScale = Math.Min(1f, Math.Min(descriptionWidth / Math.Max(1f, size.X), availableHeight / Math.Max(1f, size.Y)));
                descriptionHeight = (int)Math.Ceiling(size.Y * descriptionScale);
            }
            else
                descriptionHeight = SpriteText.getHeightOfString(description, descriptionWidth);
        }
        if (description is not null || portrait is not null)
            contentOffset += Math.Max(descriptionHeight, portraitHeight) + Gap;
        height = contentOffset + buttonArea;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        portraitBounds = new Rectangle(xPositionOnScreen + Margin + (portraitColumn - portraitWidth) / 2,
            yPositionOnScreen + ContentStart, portraitWidth, portraitHeight);
        if (tabButtons.Count > 0)
        {
            int tabWidth = (contentWidth - (tabButtons.Count - 1) * Gap) / tabButtons.Count;
            for (int i = 0; i < tabButtons.Count; i++)
                tabButtons[i].bounds = new Rectangle(xPositionOnScreen + Margin + i * (tabWidth + Gap),
                    yPositionOnScreen + Header, tabWidth, TabHeight);
        }
        int buttonWidth = (width - 2 * Margin - Gap) / Columns;

        for (int i = 0; i < buttons.Count; i++)
        {
            int x = xPositionOnScreen + Margin + i % Columns * (buttonWidth + Gap);
            int y = yPositionOnScreen + contentOffset + i / Columns * (ButtonHeight + Gap);
            buttons[i].bounds = new Rectangle(x, y, buttonWidth, ButtonHeight);
        }
    }
}
