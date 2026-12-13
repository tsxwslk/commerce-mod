using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;
using StardewValley.Objects;
using Object = StardewValley.Object;
using static CommerceMod.BouquetWorkbench;

namespace CommerceMod;

internal sealed class BouquetMenu : IClickableMenu
{
    private readonly Object bench;
    private readonly GameLocation location;
    private readonly ITranslationHelper translation;
    private readonly Recipe[] recipes;
    private readonly List<ClickableComponent> tabs = new();
    private readonly List<ClickableComponent> slots = new();
    private readonly List<ClickableComponent> arrows = new();
    private readonly Dictionary<string, int> stock = new();
    private string? flowerFilter;
    private int page;
    private int pageCount;
    private int materialColumns;
    private int detailsTop;
    private int selectedTab;
    private int focus;
    private bool waiting;

    internal BouquetMenu(Object bench, Recipe[] recipes, ITranslationHelper translation)
    {
        this.bench = bench;
        location = bench.Location;
        this.translation = translation;
        this.recipes = recipes;
        string? held = Game1.player.ActiveObject?.QualifiedItemId;
        if (held is not null && recipes.Any(recipe => recipe.UsesFlower(held)))
            flowerFilter = held;
        Layout();
        Game1.mouseCursorTransparency = 1f;
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    private static ClickableComponent Button(Rectangle bounds, int id) => new(bounds, "")
    {
        myID = id,
        upNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        downNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        leftNeighborID = ClickableComponent.SNAP_AUTOMATIC,
        rightNeighborID = ClickableComponent.SNAP_AUTOMATIC
    };

    private void Layout()
    {
        int[] visible = Enumerable.Range(0, recipes.Length).Where(i =>
            (selectedTab == 0 || recipes[i].Season == Seasons[selectedTab - 1])
            && (flowerFilter is null || recipes[i].UsesFlower(flowerFilter))).ToArray();
        width = Math.Min(768, Game1.uiViewport.Width - 56);
        materialColumns = width >= 540 ? 2 : 1;
        int columns = Math.Clamp((width - 48) / 96, 1, 5);
        int step = (width - 48) / columns;
        int fixedHeight = 184 + 36 * (4 / materialColumns);
        int available = Game1.uiViewport.Height - 40 - fixedHeight;
        int rows = Math.Clamp(available / 86, 1, Math.Max(1, (visible.Length + columns - 1) / columns));
        int rowHeight = Math.Clamp(available / rows, 76, 116);
        int capacity = rows * columns;
        pageCount = Math.Max(1, (visible.Length + capacity - 1) / capacity);
        page = Math.Clamp(page, 0, pageCount - 1);
        height = fixedHeight + rows * rowHeight;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        detailsTop = yPositionOnScreen + 132 + rows * rowHeight;
        initializeUpperRightCloseButton();
        tabs.Clear();
        slots.Clear();
        arrows.Clear();
        int inset = pageCount > 1 ? 72 : 24;
        int tabWidth = (width - 2 * inset) / (Seasons.Length + 1);
        int tabTop = yPositionOnScreen + 64;
        for (int i = 0; i <= Seasons.Length; i++)
            tabs.Add(Button(new Rectangle(xPositionOnScreen + inset + tabWidth * i, tabTop, tabWidth - 4, 44), 100 + i));
        if (pageCount > 1)
        {
            arrows.Add(Button(new Rectangle(xPositionOnScreen + 20, tabTop, 44, 44), 110));
            arrows.Add(Button(new Rectangle(xPositionOnScreen + width - 64, tabTop, 44, 44), 111));
        }
        int[] items = visible.Skip(page * capacity).Take(capacity).ToArray();
        int left = xPositionOnScreen + (width - Math.Min(items.Length, columns) * step) / 2;
        for (int i = 0; i < items.Length; i++)
        {
            int x = left + i % columns * step;
            int y = yPositionOnScreen + 116 + i / columns * rowHeight;
            slots.Add(Button(new Rectangle(x, y, step - 4, rowHeight - 4), items[i]));
        }
        focus = slots.Count > 0 ? slots[0].myID : -1;
        populateClickableComponentList();
    }

    public override void populateClickableComponentList() => allClickableComponents = tabs.Concat(slots).Concat(arrows).ToList();

    public override void snapToDefaultClickableComponent()
    {
        currentlySnappedComponent = slots.FirstOrDefault() ?? tabs[selectedTab];
        snapCursorToCurrentSnappedComponent();
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Refresh();

    private void Refresh()
    {
        Layout();
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    private void ChangePage(int delta)
    {
        if (pageCount <= 1 || delta == 0)
            return;
        page = (page + delta + pageCount) % pageCount;
        Refresh();
        Game1.playSound("shwip");
    }

    public override void receiveScrollWheelAction(int direction) => ChangePage(-Math.Sign(direction));

    public override void receiveGamePadButton(Buttons button)
    {
        if (button == Buttons.LeftShoulder)
            ChangePage(-1);
        else if (button == Buttons.RightShoulder)
            ChangePage(1);
        else
            base.receiveGamePadButton(button);
    }

    private bool IsAvailable() => Game1.currentLocation == location
        && location.objects.TryGetValue(bench.TileLocation, out Object placed) && ReferenceEquals(placed, bench)
        && bench.heldObject.Value is null;

    public override void update(GameTime time)
    {
        base.update(time);
        if (!IsAvailable() && Game1.activeClickableMenu == this)
            exitThisMenu();
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        int arrow = arrows.FindIndex(button => button.containsPoint(x, y));
        if (arrow >= 0)
        {
            ChangePage(arrow == 0 ? -1 : 1);
            return;
        }
        int tab = tabs.FindIndex(button => button.containsPoint(x, y));
        if (tab >= 0)
        {
            selectedTab = tab;
            flowerFilter = null;
            page = 0;
            Refresh();
            Game1.playSound("shwip");
            return;
        }
        var slot = slots.Find(button => button.containsPoint(x, y));
        if (slot is null)
        {
            base.receiveLeftClick(x, y, playSound);
            return;
        }
        if (waiting || !IsAvailable())
            return;
        focus = slot.myID;
        Recipe recipe = recipes[focus];
        Chest[] chests = Nearby(bench).Where(chest => !chest.GetMutex().IsLocked()).ToArray();
        if (!CanMake(Sources(Game1.player, chests), recipe))
        {
            Game1.playSound("cancel");
            return;
        }
        if (!Context.IsMultiplayer)
        {
            Make(recipe, chests);
            return;
        }

        waiting = true;
        var locks = chests.Select(chest => chest.GetMutex()).ToList();
        locks.Add(Game1.player.team.GetOrCreateGlobalInventoryMutex(CommerceBoard.WorkbenchId));
        new MultipleMutexRequest(locks, request =>
        {
            try
            {
                if (Game1.activeClickableMenu == this && IsAvailable())
                    Make(recipe, Nearby(bench).Intersect(chests));
            }
            finally
            {
                request.ReleaseLocks();
                waiting = false;
            }
        }, _ =>
        {
            waiting = false;
            if (Game1.activeClickableMenu == this)
                Game1.showRedMessage(translation.Get("bouquet.busy"));
        });
    }

    private void Make(Recipe recipe, IEnumerable<Chest> chests)
    {
        if (!Start(bench, Game1.player, recipe, Sources(Game1.player, chests)))
        {
            Game1.playSound("cancel");
            return;
        }
        exitThisMenu(playSound: false);
        Game1.playSound("Ship");
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.6f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        int center = xPositionOnScreen + width / 2;
        string title = bench.DisplayName;
        if (flowerFilter is not null)
            title += " · " + ItemRegistry.GetDataOrErrorItem(flowerFilter).DisplayName;
        if (pageCount > 1)
            title += $"  {page + 1}/{pageCount}";
        if (SpriteText.getWidthOfString(title) < width - 112)
            SpriteText.drawStringHorizontallyCenteredAt(b, title, center, yPositionOnScreen + 15);
        else
            Text(b, title, center, yPositionOnScreen + 36, width - 112, Game1.textColor);
        Point cursor = Game1.getMousePosition(ui_scale: true);
        bool Hover(ClickableComponent button) => button.bounds.Contains(cursor)
            || (Game1.options.gamepadControls && currentlySnappedComponent == button);
        for (int i = 0; i < tabs.Count; i++)
        {
            Rectangle box = tabs[i].bounds;
            Frame(b, box, flowerFilter is null && i == selectedTab ? new Color(193, 232, 152) : Hover(tabs[i]) ? Color.Wheat : Color.White);
            string tab = i == 0 ? "all" : Seasons[i - 1];
            Text(b, translation.Get("bouquet." + tab), box.Center.X, box.Center.Y, box.Width - 10, Game1.textColor);
        }
        for (int i = 0; i < arrows.Count; i++)
        {
            Rectangle box = arrows[i].bounds;
            b.Draw(Game1.mouseCursors, box, new Rectangle(i == 0 ? 352 : 365, 495, 12, 11),
                Hover(arrows[i]) ? Color.Wheat : Color.White);
        }

        stock.Clear();
        foreach (var inventory in Sources(Game1.player, Nearby(bench).Where(chest => !chest.GetMutex().IsLocked())))
        {
            foreach (var item in inventory)
            {
                if (item is not null)
                    stock[item.QualifiedItemId] = stock.GetValueOrDefault(item.QualifiedItemId) + item.Stack;
            }
        }
        foreach (var slot in slots)
        {
            Recipe recipe = recipes[slot.myID];
            bool enabled = recipe.Materials.All(m => stock.GetValueOrDefault(m.Id) >= m.Count);
            if (Hover(slot))
                focus = slot.myID;
            Rectangle box = slot.bounds;
            Frame(b, box, slot.myID == focus ? new Color(255, 229, 156) : enabled ? Color.White : Color.LightGray);
            var data = ItemRegistry.GetDataOrErrorItem(recipe.OutputId);
            int size = box.Height >= 102 ? 64 : box.Height >= 86 ? 48 : 32;
            b.Draw(data.GetTexture(), new Rectangle(box.Center.X - size / 2, box.Center.Y - size / 2 - 12, size, size),
                data.GetSourceRect(), enabled ? Color.White : Color.White * 0.45f);
            Text(b, data.DisplayName, box.Center.X, box.Bottom - 19, box.Width - 14, Game1.textColor * (enabled ? 1f : 0.6f));
        }

        if (focus >= 0)
            DrawMaterials(b, recipes[focus]);
        upperRightCloseButton.draw(b);
        drawMouse(b);
    }

    private void DrawMaterials(SpriteBatch b, Recipe current)
    {
        int right = xPositionOnScreen + width;
        string duration = translation.Get("bouquet.time", new { minutes = current.Rule.MinutesUntilReady });
        Text(b, translation.Get("bouquet.stock"), xPositionOnScreen + width / 4, detailsTop, width / 2 - 48, Game1.textColor);
        int price = Game1.objectData[ItemRegistry.GetDataOrErrorItem(current.OutputId).ItemId].Price;
        Text(b, $"{price}g   {duration}", right - width / 4, detailsTop, width / 2 - 48, Game1.textColor);
        int columnWidth = (width - 48) / materialColumns;
        for (int i = 0; i < current.Materials.Length; i++)
        {
            Material material = current.Materials[i];
            int row = detailsTop + 34 + i / materialColumns * 36;
            int left = xPositionOnScreen + 24 + i % materialColumns * columnWidth;
            var ingredient = ItemRegistry.GetDataOrErrorItem(material.Id);
            int count = stock.GetValueOrDefault(material.Id);
            b.Draw(ingredient.GetTexture(), new Rectangle(left + 8, row - 16, 32, 32), ingredient.GetSourceRect(), Color.White);
            Text(b, ingredient.DisplayName, left + columnWidth / 2 - 23, row, columnWidth - 136, Game1.textColor);
            Text(b, $"{count} / {material.Count}", left + columnWidth - 48, row, 84, count < material.Count ? Color.Firebrick : Color.DarkGreen);
        }
    }

    private static void Frame(SpriteBatch b, Rectangle box, Color tint) => drawTextureBox(b, Game1.menuTexture,
        new Rectangle(0, 256, 60, 60), box.X, box.Y, box.Width, box.Height, tint, 0.55f, drawShadow: false);

    private static void Text(SpriteBatch b, string text, int x, int y, int maxWidth, Color color)
    {
        Vector2 size = Game1.smallFont.MeasureString(text);
        float scale = Math.Min(0.92f, maxWidth / Math.Max(1f, size.X));
        b.DrawString(Game1.smallFont, text, new Vector2(x, y), color, 0f, size / 2, scale, SpriteEffects.None, 1f);
    }
}
