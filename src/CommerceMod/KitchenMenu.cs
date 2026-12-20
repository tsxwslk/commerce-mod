using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using Object = StardewValley.Object;
using static CommerceMod.RestaurantKitchen;

namespace CommerceMod;

internal sealed class KitchenMenu : IClickableMenu
{
    private const int Filter = -21, Prev = -22, Next = -23, Minus = -24, Plus = -25, Five = -26, Max = -27,
        Add = -28, Collect = -29, MoreJobs = -30, Pin = -31, MoreIngredients = -32;
    private const string PinKey = "tsxwslk.CommerceMod/KitchenPinned/";
    private readonly Object stove;
    private readonly GameLocation room;
    private readonly ITranslationHelper text;
    private readonly Dish[] dishes;
    private readonly List<ClickableComponent> buttons = new();
    private readonly Dictionary<int, int> available = new();
    private KitchenQueue queue = new();
    private Stock stock = null!;
    private int focus = -1, times = 1, page, pages, jobPage, ingredientPage, fridgeCount;
    private bool craftableOnly, waiting;
    private long nextClick;
    private int Left => xPositionOnScreen + 24;
    private int Span => width - 48;
    private int Bottom => yPositionOnScreen + height;
    private int Limit => focus < 0 ? 0 : Math.Min(available[focus], queue.Space / dishes[focus].Recipe.numberProducedPerCraft);
    private string T(string key, object? tokens = null) => text.Get("kitchen." + key, tokens);
    private bool Pinned(int i) => Game1.player.modData.ContainsKey(PinKey + dishes[i].Recipe.name);

    internal KitchenMenu(Object stove, ITranslationHelper text)
    {
        this.stove = stove;
        room = stove.Location;
        this.text = text;
        dishes = Learned(Game1.player).OrderBy(d => d.Food.DisplayName, StringComparer.CurrentCulture).ToArray();
        Refresh();
        Game1.mouseCursorTransparency = 1f;
        if (Game1.options.SnappyMenus)
            snapToDefaultClickableComponent();
    }

    private void Refresh()
    {
        var fridges = Fridges(room).ToArray();
        fridgeCount = fridges.Length;
        stock = new Stock(Game1.player, fridges);
        queue = KitchenQueue.Read(stove);
        for (int i = 0; i < dishes.Length; i++)
            available[i] = stock.Available(dishes[i].Recipe);
        Layout();
    }

    private void Layout()
    {
        width = Math.Min(900, Game1.uiViewport.Width - 16);
        int columns = Math.Clamp(Span / 154, 1, 5);
        var visible = available.Keys.Where(i => !craftableOnly || available[i] > 0)
            .OrderByDescending(Pinned).ThenByDescending(i => available[i] > 0).ToArray();
        int rows = Math.Clamp((visible.Length + columns - 1) / columns, 1, Math.Clamp((Game1.uiViewport.Height - 384) / 74, 1, 4));
        height = 368 + rows * 74;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        initializeUpperRightCloseButton();
        int capacity = rows * columns;
        pages = Math.Max(1, (visible.Length + capacity - 1) / capacity);
        page = Math.Clamp(page, 0, pages - 1);
        int[] shown = visible.Skip(page * capacity).Take(capacity).ToArray();
        if (!shown.Contains(focus))
        {
            focus = shown.FirstOrDefault(-1);
            times = 1;
            ingredientPage = 0;
        }
        times = Math.Clamp(times, 1, Math.Max(1, Limit));
        buttons.Clear();
        void Button(int id, int x, int y, int w, int h) => buttons.Add(new(new Rectangle(Left + x, y, w, h), "")
        {
            myID = id, upNeighborID = ClickableComponent.SNAP_AUTOMATIC, downNeighborID = ClickableComponent.SNAP_AUTOMATIC,
            leftNeighborID = ClickableComponent.SNAP_AUTOMATIC, rightNeighborID = ClickableComponent.SNAP_AUTOMATIC
        });
        int top = yPositionOnScreen + 56;
        Button(Filter, 0, top, Span / 5, 42);
        if (pages > 1)
        {
            Button(Prev, Span - 142, top, 40, 42);
            Button(Next, Span - 40, top, 40, 42);
        }
        int step = Span / columns;
        for (int i = 0; i < shown.Length; i++)
            Button(shown[i], i % columns * step, top + 50 + i / columns * 74, step - 3, 70);
        int unit = Span / 12;
        void Control(int id, int start, int length) => Button(id, unit * start, Bottom - 156, length * unit - 3, 46);
        Control(Pin, 0, 2);
        Control(Minus, 2, 1);
        Control(Plus, 5, 1);
        Control(Five, 6, 1);
        Control(Max, 7, 2);
        Control(Add, 9, 3);
        Button(Collect, unit * 9, Bottom - 104, 3 * unit - 3, 42);
        if (focus >= 0 && dishes[focus].Recipe.recipeList.Count > 6)
            Button(MoreIngredients, Span - 40, Bottom - 219, 40, 42);
        jobPage = Math.Min(jobPage, Math.Max(0, (queue.Jobs.Count - 1) / 3));
        if (queue.Jobs.Count > 3)
            Button(MoreJobs, Span - 44, Bottom - 58, 40, 38);
        populateClickableComponentList();
        if (currentlySnappedComponent != null)
            currentlySnappedComponent = buttons.Find(c => c.myID == currentlySnappedComponent.myID) ?? buttons[0];
    }

    public override void populateClickableComponentList() => allClickableComponents = buttons.ToList();
    public override void snapToDefaultClickableComponent()
    {
        currentlySnappedComponent = buttons.Find(c => c.myID >= 0) ?? buttons[0];
        snapCursorToCurrentSnappedComponent();
    }
    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Layout();
    public override void receiveScrollWheelAction(int direction) => ChangePage(-Math.Sign(direction));
    public override void receiveGamePadButton(Buttons button)
    {
        if (button is Buttons.LeftShoulder or Buttons.RightShoulder)
            ChangePage(button == Buttons.LeftShoulder ? -1 : 1);
        else base.receiveGamePadButton(button);
    }

    private void ChangePage(int delta)
    {
        if (pages < 2) return;
        page = (page + delta + pages) % pages;
        Layout();
        if (Game1.options.SnappyMenus) snapToDefaultClickableComponent();
        Game1.playSound("shwip");
    }

    private bool IsHere() => FarmRestaurant.CurrentRoom() == room && room.objects.TryGetValue(stove.TileLocation, out Object obj)
        && ReferenceEquals(obj, stove) && Utility.tileWithinRadiusOfPlayer((int)stove.TileLocation.X, (int)stove.TileLocation.Y, 1, Game1.player);

    public override void update(GameTime time)
    {
        base.update(time);
        if (!IsHere() && Game1.activeClickableMenu == this) exitThisMenu();
        else if (Context.IsMultiplayer && !waiting && Game1.ticks % 30 == 0) Refresh();
    }

    private bool Enabled(int id) => !waiting && id switch
    {
        Minus => times > 1, Plus or Five or Max => times < Limit, Pin => focus >= 0,
        Add => times <= Limit, Collect => queue.Ready.Count > 0, _ => true
    };

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (!IsHere() || waiting) return;
        if (buttons.Find(b => b.containsPoint(x, y)) is not { } button)
        {
            base.receiveLeftClick(x, y, playSound);
            return;
        }
        if (!Enabled(button.myID)) { Game1.playSound("cancel"); return; }
        switch (button.myID)
        {
            case Prev: ChangePage(-1); return;
            case Next: ChangePage(1); return;
            case Filter: craftableOnly = !craftableOnly; page = 0; Layout(); break;
            case Pin:
                string key = PinKey + dishes[focus].Recipe.name;
                if (!Game1.player.modData.Remove(key)) Game1.player.modData[key] = "1";
                page = 0;
                Layout();
                break;
            case Minus: times--; break;
            case Plus: times++; break;
            case Five: times = Math.Min(Limit, times + 5); break;
            case Max: times = Limit; break;
            case MoreJobs: jobPage = (jobPage + 1) % ((queue.Jobs.Count + 2) / 3); break;
            case MoreIngredients: ingredientPage = (ingredientPage + 1) % ((dishes[focus].Recipe.recipeList.Count + 5) / 6); break;
            case Add:
                if (Environment.TickCount64 >= nextClick) Submit(dishes[focus], times);
                return;
            case Collect:
                queue = KitchenQueue.Read(stove);
                queue.Collect(stove, Game1.player);
                if (queue.Ready.Count > 0) Game1.showRedMessage(T("full"));
                Refresh();
                break;
            default: focus = button.myID; times = 1; ingredientPage = 0; Layout(); break;
        }
        Game1.playSound("shwip");
    }

    private void Submit(Dish dish, int count)
    {
        var fridges = Fridges(room).ToArray();
        void Apply(IEnumerable<Chest> sources)
        {
            if (Start(stove, Game1.player, dish, count, sources))
            {
                nextClick = Environment.TickCount64 + 350;
                times = 1;
                Game1.playSound("Ship");
            }
            else Game1.showRedMessage(T("changed"));
        }
        if (!Context.IsMultiplayer || fridges.Length == 0)
        {
            Apply(fridges);
            Refresh();
            return;
        }
        waiting = true;
        new MultipleMutexRequest(fridges.Select(c => c.GetMutex()).ToList(), request =>
        {
            try
            {
                if (Game1.activeClickableMenu == this && IsHere())
                    Apply(fridges.Where(c => room.objects.TryGetValue(c.TileLocation, out Object obj) && ReferenceEquals(c, obj)));
            }
            finally
            {
                request.ReleaseLocks();
                waiting = false;
                Refresh();
            }
        }, _ =>
        {
            waiting = false;
            if (Game1.activeClickableMenu == this) { Game1.showRedMessage(T("changed")); Refresh(); }
        });
    }

    private static void Label(SpriteBatch b, string label, int x, int y, int maxWidth, Color? color = null)
    {
        Vector2 size = Game1.smallFont.MeasureString(label);
        b.DrawString(Game1.smallFont, label, new Vector2(x, y), color ?? Game1.textColor, 0f, size / 2,
            Math.Min(0.95f, maxWidth / Math.Max(1f, size.X)), SpriteEffects.None, 1f);
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.6f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        int center = Left + Span / 2, top = yPositionOnScreen;
        Label(b, stove.DisplayName, center, top + 32, Span - 100);
        Label(b, T("stock", new { count = fridgeCount }), Left + Span / 5 + (Span * 4 / 5 - 145) / 2, top + 77, Span * 4 / 5 - 155);
        if (pages > 1) Label(b, $"{page + 1}/{pages}", Left + Span - 71, top + 77, 59);
        Point mouse = Game1.getMousePosition(ui_scale: true);
        foreach (var button in buttons)
        {
            int id = button.myID;
            Rectangle box = button.bounds;
            bool active = id == focus && id >= 0 || id is Add or Collect || id == Filter && craftableOnly || id == Pin && focus >= 0 && Pinned(focus);
            Color tint = !Enabled(id) ? Color.LightGray : box.Contains(mouse) ? Color.Wheat : active ? new Color(193, 232, 152) : Color.White;
            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), box.X, box.Y, box.Width, box.Height, tint, 0.55f, false);
            if (id >= 0)
            {
                var food = dishes[id].Food;
                var data = ItemRegistry.GetDataOrErrorItem(food.QualifiedItemId);
                b.Draw(data.GetTexture(), new Rectangle(box.X + 8, box.Y + 15, 40, 40), data.GetSourceRect(), Color.White);
                int x = box.Center.X + 20;
                Label(b, food.DisplayName, x, box.Y + 22, box.Width - 58);
                Label(b, T("available", new { count = available[id] }), x, box.Y + 48, box.Width - 58,
                    available[id] > 0 ? Color.DarkGreen : Color.Firebrick);
                continue;
            }
            string label = id switch
            {
                Filter => text.Get("bouquet.craftable"), Prev => "<", Minus => "-", Plus => "+", Five => "+5",
                Pin => text.Get(focus >= 0 && Pinned(focus) ? "bouquet.pinned" : "bouquet.pin"), Max => text.Get("bouquet.max"),
                Add => text.Get("bouquet.append"), Collect => text.Get("bouquet.collect", new { count = queue.Ready.Values.Sum() }), _ => ">"
            };
            Label(b, label, box.Center.X, box.Center.Y, box.Width - 12, Game1.textColor * (Enabled(id) ? 1f : 0.5f));
        }
        if (focus < 0) Label(b, T("empty"), center, top + 140, Span);
        else DrawDish(b, dishes[focus]);
        string count = Limit > 0 ? $"{times} / {Limit}" : focus < 0 ? "—" : T(available[focus] == 0 ? "missing" : "capacity");
        Label(b, count, Left + Span / 12 * 4, Bottom - 133, Span / 6 - 8, Limit > 0 ? Game1.textColor : Color.Firebrick);
        string status = queue.Ready.Count > 0 ? T("blocked") : queue.Jobs.Count == 0 ? T("idle") :
            T("running", new { name = ItemRegistry.GetDataOrErrorItem(queue.Jobs[0].Output).DisplayName, minutes = queue.Remaining });
        Label(b, status, Left + Span * 3 / 8, Bottom - 83, Span * 3 / 4 - 15, queue.Ready.Count > 0 ? Color.Firebrick : Game1.textColor);
        string jobs = queue.Jobs.Count == 0 ? T("hint") : string.Join("   /   ", queue.Jobs.Skip(jobPage * 3).Take(3)
            .Select(job => $"{ItemRegistry.GetDataOrErrorItem(job.Output).DisplayName} 脳{job.Times * job.Yield}"));
        Label(b, jobs, center, Bottom - 40, Span - 100);
        upperRightCloseButton?.draw(b);
        drawMouse(b);
    }

    private void DrawDish(SpriteBatch b, Dish dish)
    {
        var recipe = dish.Recipe;
        int y = Bottom - 246;
        Label(b, T("batch", new { name = dish.Food.DisplayName, times, servings = times * recipe.numberProducedPerCraft,
            minutes = times * KitchenQueue.Minutes, price = MarketPrice.GetSalePrice(dish.Food) }), Left + Span / 2, y, Span - 10);
        int columns = Math.Min(3, recipe.recipeList.Count - ingredientPage * 6);
        int step = Math.Min(280, (Span - (recipe.recipeList.Count > 6 ? 46 : 0)) / columns);
        int start = Left + (Span - step * columns) / 2;
        int i = 0;
        foreach (var (id, amount) in recipe.recipeList.Skip(ingredientPage * 6).Take(6))
        {
            int x = start + step * (i % 3), row = y + (recipe.recipeList.Count <= 3 ? 44 : 33) + i / 3 * 32;
            var ingredient = ItemRegistry.GetDataOrErrorItem(recipe.getSpriteIndexFromRawIndex(id));
            int have = stock.Count(id), need = times * amount;
            string label = $"{recipe.getNameFromIndex(id)}  {have}/{need}";
            int size = Math.Min(step - 36, (int)(Game1.smallFont.MeasureString(label).X * 0.95f));
            b.Draw(ingredient.GetTexture(), new Rectangle(x + (step - size) / 2 - 18, row - 14, 28, 28), ingredient.GetSourceRect(), Color.White);
            Label(b, label, x + step / 2 + 17, row, step - 36,
                have >= need ? Color.DarkGreen : Color.Firebrick);
            i++;
        }
    }
}
