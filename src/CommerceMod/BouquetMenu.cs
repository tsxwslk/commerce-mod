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
    private long nextSubmit;
    private bool craftableOnly;
    private int quantity = 1;
    private int queuePage;
    private BouquetQueue queue = new();
    private readonly List<ClickableComponent> controls = new();
    private const int Filter = 120, Less = 121, More = 122, Five = 123, Max = 124, Add = 125,
        Collect = 126, Previous = 127, Next = 128;
    private const string FavoritesKey = "tsxwslk.CommerceMod/BouquetFavorites";
    private readonly HashSet<string> favorites = new((Game1.player.modData.GetValueOrDefault(FavoritesKey) ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries));
    private const int Favorite = 129;
    private bool CanSubmit => Environment.TickCount64 >= nextSubmit && quantity <= Limit;
    private string T(string key, object? tokens = null) => translation.Get("bouquet." + key, tokens);

    private void ReadStock()
    {
        stock.Clear();
        foreach (var inventory in Sources(Game1.player, Nearby(bench).Where(chest => !chest.GetMutex().IsLocked())))
        {
            foreach (var item in inventory)
            {
                if (item is not null)
                    stock[item.QualifiedItemId] = stock.GetValueOrDefault(item.QualifiedItemId) + item.Stack;
            }
        }
        queue = BouquetQueue.Read(bench);
    }

    private int Available(Recipe recipe) => recipe.Materials.Min(m => stock.GetValueOrDefault(m.Id) / m.Count);
    private int Limit => focus < 0 || bench.readyForHarvest.Value ? 0 : Math.Min(queue.Space(bench), Available(recipes[focus]));
    private int QueuePages => Math.Max(1, (queue.Waiting.Count + 2) / 3);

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
        ReadStock();
        int[] visible = Enumerable.Range(0, recipes.Length).Where(i =>
            (selectedTab == 0 || recipes[i].Season == Seasons[selectedTab - 1])
            && (flowerFilter is null || recipes[i].UsesFlower(flowerFilter))
            && (!craftableOnly || Available(recipes[i]) > 0))
            .OrderByDescending(i => favorites.Contains(recipes[i].OutputId)).ToArray();
        width = Math.Min(844, Game1.uiViewport.Width - 56);
        materialColumns = width >= 460 ? 2 : 1;
        int columns = Math.Clamp((width - 48) / 112, 1, selectedTab == 0 ? 6 : 5);
        if (visible.Length == 9 && columns >= 3 && Game1.uiViewport.Height >= 680)
            columns = 3;
        int step = (width - 48) / columns;
        int fixedHeight = 324 + 36 * (4 / materialColumns);
        int available = Game1.uiViewport.Height - 40 - fixedHeight;
        int rows = Math.Clamp(available / 78, 1, Math.Max(1, (visible.Length + columns - 1) / columns));
        int rowHeight = Math.Clamp(available / rows, 68, 106);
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
        int tabWidth = (width - 2 * inset) / (Seasons.Length + 2);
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
        if (!slots.Any(slot => slot.myID == focus))
        {
            focus = slots.FirstOrDefault()?.myID ?? -1;
            quantity = 1;
        }
        controls.Clear();
        controls.Add(Button(new Rectangle(xPositionOnScreen + inset + tabWidth * 5, tabTop, tabWidth - 4, 44), Filter));
        int bottom = yPositionOnScreen + height;
        int unit = (width - 48) / 12;
        void Control(int id, int start, int length) => controls.Add(Button(new Rectangle(
            xPositionOnScreen + 24 + unit * start, bottom - 167, length * unit - 4, 46), id));
        Control(Favorite, 0, 2);
        Control(Less, 2, 1);
        Control(More, 5, 1);
        Control(Five, 6, 1);
        Control(Max, 7, 2);
        Control(Add, 9, 3);
        controls.Add(Button(new Rectangle(xPositionOnScreen + width - 24 - unit * 3, bottom - 110, unit * 3 - 4, 44), Collect));
        queuePage = Math.Clamp(queuePage, 0, QueuePages - 1);
        if (QueuePages > 1)
        {
            controls.Add(Button(new Rectangle(xPositionOnScreen + 24, bottom - 62, 40, 38), Previous));
            controls.Add(Button(new Rectangle(xPositionOnScreen + width - 64, bottom - 62, 40, 38), Next));
        }
        populateClickableComponentList();
        if (currentlySnappedComponent is { } old)
            currentlySnappedComponent = allClickableComponents.Find(c => c.myID == old.myID) ?? tabs[selectedTab];
    }

    public override void populateClickableComponentList() => allClickableComponents = tabs.Concat(slots).Concat(arrows).Concat(controls).ToList();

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
        && Utility.tileWithinRadiusOfPlayer((int)bench.TileLocation.X, (int)bench.TileLocation.Y, 1, Game1.player);

    public override void update(GameTime time)
    {
        base.update(time);
        if (!IsAvailable() && Game1.activeClickableMenu == this)
            exitThisMenu();
        else if (!waiting && Context.IsMultiplayer && Game1.ticks % 30 == 0)
            Layout();
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (waiting || !IsAvailable())
            return;
        if (controls.Find(button => button.containsPoint(x, y)) is { } control)
        {
            ClickControl(control.myID);
            return;
        }
        int arrow = arrows.FindIndex(button => button.containsPoint(x, y));
        if (arrow >= 0)
        {
            ChangePage(arrow == 0 ? -1 : 1);
            return;
        }
        int tab = tabs.FindIndex(button => button.containsPoint(x, y));
        if (tab >= 0)
        {
            quantity = 1;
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
        if (slot.myID != focus)
            quantity = 1;
        focus = slot.myID;
        Game1.playSound("smallSelect");
    }

    private void ClickControl(int id)
    {
        switch (id)
        {
            case Filter:
                craftableOnly = !craftableOnly;
                page = 0;
                quantity = 1;
                Refresh();
                break;
            case Favorite when focus >= 0:
                string key = recipes[focus].OutputId;
                if (!favorites.Add(key))
                    favorites.Remove(key);
                Game1.player.modData[FavoritesKey] = string.Join(",", favorites);
                Refresh();
                break;
            case Less: quantity = Math.Max(1, quantity - 1); break;
            case More: quantity = Math.Max(1, Math.Min(Limit, quantity + 1)); break;
            case Five: quantity = Math.Max(1, Math.Min(Limit, quantity + 5)); break;
            case Max: quantity = Math.Max(1, Limit); break;
            case Previous: queuePage = (queuePage + QueuePages - 1) % QueuePages; break;
            case Next: queuePage = (queuePage + 1) % QueuePages; break;
            case Add when CanSubmit:
                Submit(recipes[focus], quantity);
                return;
            case Collect when queue.Ready(bench) > 0:
                Submit(null, 0);
                return;
            default: Game1.playSound("cancel"); return;
        }
        Game1.playSound("shwip");
    }

    private void Submit(Recipe? recipe, int count)
    {
        Chest[] chests = recipe is null ? Array.Empty<Chest>() : Nearby(bench).Where(chest => !chest.GetMutex().IsLocked()).ToArray();
        if (!Context.IsMultiplayer)
        {
            Apply(recipe, count, chests);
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
                    Apply(recipe, count, Nearby(bench).Intersect(chests));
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

    private void Apply(Recipe? recipe, int count, IEnumerable<Chest> chests)
    {
        if (recipe is null)
            BouquetQueue.Collect(bench, Game1.player);
        else if (Start(bench, Game1.player, recipe, Sources(Game1.player, chests), count))
        {
            quantity = 1;
            nextSubmit = Environment.TickCount64 + 350;
            Game1.playSound("Ship");
        }
        else
            Game1.playSound("cancel");
        Layout();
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

        foreach (var slot in slots)
        {
            Recipe recipe = recipes[slot.myID];
            bool enabled = recipe.Materials.All(m => stock.GetValueOrDefault(m.Id) >= m.Count);

            Rectangle box = slot.bounds;
            Frame(b, box, slot.myID == focus ? new Color(255, 229, 156) : Hover(slot) ? Color.Wheat : enabled ? Color.White : Color.LightGray);
            var data = ItemRegistry.GetDataOrErrorItem(recipe.OutputId);
            int size = box.Height >= 102 ? 64 : box.Height >= 86 ? 48 : 32;
            b.Draw(data.GetTexture(), new Rectangle(box.Center.X - size / 2, box.Center.Y - size / 2 - 12, size, size),
                data.GetSourceRect(), enabled ? Color.White : Color.White * 0.45f);
            Text(b, data.DisplayName, box.Center.X, box.Bottom - 19, box.Width - 14, Game1.textColor * (enabled ? 1f : 0.6f));
        }

        if (focus >= 0)
            DrawMaterials(b, recipes[focus]);
        else
            Text(b, T("empty"), center, (detailsTop + yPositionOnScreen + 110) / 2, width - 60, Game1.textColor);
        DrawControls(b, Hover);
        upperRightCloseButton.draw(b);
        drawMouse(b);
    }

    private void DrawMaterials(SpriteBatch b, Recipe current)
    {
        int right = xPositionOnScreen + width;
        string title = ItemRegistry.GetDataOrErrorItem(current.OutputId).DisplayName;
        Text(b, title + "  ×" + quantity + "   " + T("time", new { minutes = quantity * current.Rule.MinutesUntilReady }),
            xPositionOnScreen + width / 4, detailsTop, width / 2 - 42, Game1.textColor);
        Text(b, T("stock"), right - width / 4, detailsTop, width / 2 - 42, Game1.textColor);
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
            int need = quantity * material.Count;
            Text(b, $"{count} / {need}", left + columnWidth - 48, row, 84, count < need ? Color.Firebrick : Color.DarkGreen);
        }
    }

    private void DrawControls(SpriteBatch b, Func<ClickableComponent, bool> hover)
    {
        int bottom = yPositionOnScreen + height;
        int unit = (width - 48) / 12;
        int left = xPositionOnScreen + 24;
        bool favorite = focus >= 0 && favorites.Contains(recipes[focus].OutputId);
        int ready = queue.Ready(bench);
        foreach (var button in controls)
        {
            int id = button.myID;
            string label = id switch
            {
                Filter => T("craftable"), Favorite => T(favorite ? "pinned" : "pin"),
                Less => "-", More => "+", Five => "+5", Max => T("max"),
                Add => T(bench.heldObject.Value is null ? "make" : "append"),
                Collect => T("collect", new { count = ready }), Previous => "<", _ => ">"
            };
            bool enabled = !waiting && id switch
            {
                Less => quantity > 1, More or Five or Max => quantity < Limit,
                Add => CanSubmit, Collect => ready > 0, Favorite => focus >= 0, _ => true
            };
            bool active = id is Add or Collect || (id == Favorite && favorite) || (id == Filter && craftableOnly);
            Rectangle box = button.bounds;
            Frame(b, box, !enabled ? Color.LightGray : hover(button) ? Color.Wheat : active ? new Color(193, 232, 152) : Color.White);
            Text(b, label, box.Center.X, box.Center.Y, box.Width - 10, Game1.textColor * (enabled ? 1f : 0.55f));
        }
        Text(b, $"{quantity} / {Limit}", left + unit * 4, bottom - 144, unit * 2 - 6, Game1.textColor);
        string status = bench.readyForHarvest.Value ? T("done") : bench.heldObject.Value is Object output
            ? T("working", new { name = output.DisplayName, minutes = bench.MinutesUntilReady }) : T("idle");
        Text(b, status, left + unit * 9 / 2, bottom - 88, unit * 9 - 10, Game1.textColor);
        string line = queue.Waiting.Count == 0 ? T("prepay") : T("waiting", new { count = queue.Waiting.Sum(batch => batch.Count) })
            + "  " + string.Join("   /   ", queue.Waiting.Skip(queuePage * 3).Take(3)
                .Select(job => $"{ItemRegistry.GetDataOrErrorItem(job.Output).DisplayName} ×{job.Count}"));
        Text(b, line, xPositionOnScreen + width / 2, bottom - 43, width - (QueuePages > 1 ? 142 : 60), Game1.textColor);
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
