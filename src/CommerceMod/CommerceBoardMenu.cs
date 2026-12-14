using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace CommerceMod;

internal sealed class CommerceBoardMenu : IClickableMenu
{
    private enum Mode { Browse, Adjust, Cancel, Reward }
    private sealed record Row(string Text, Color Color, string? Icon = null, bool Check = false,
        DeliveryPlan.Pick? Pick = null, string? Hint = null);
    private sealed record Button(string Label, Action? Click);
    private sealed record Listing(string Label, BoardEntry? Entry, Action Click);
    private static readonly Color Green = new(34, 104, 47);
    private static readonly Color Red = new(160, 48, 25);
    private static readonly Color Brown = new(117, 64, 32);
    private readonly CommerceBoard board;
    private readonly ITranslationHelper translation;
    private readonly Point boardTile;
    private readonly List<Listing> list = new();
    private readonly List<Row> rows = new();
    private readonly List<Button> buttons = new();
    private readonly List<(Rectangle Box, Action Click)> targets = new();
    private BoardEntry[] entries = Array.Empty<BoardEntry>();
    private BoardEntry? selected;
    private Texture2D? portrait;
    private DeliveryPlan plan = new(Array.Empty<DeliveryGoods>());
    private BoardPage page;
    private Mode mode;
    private bool futureOpen;
    private bool unlocksOpen = true;
    private bool recentOpen = true;
    private int first, offset, day;
    private Rectangle left, right, body;
    private string? tooltip;
    private Point mouse;
    private int ListSize => Math.Max(1, left.Height / 66);
    private int RowSize => Math.Max(36, Game1.smallFont.LineSpacing + 4);
    private int Capacity => Math.Max(1, body.Height / RowSize);
    private string T(string key, object? values = null) => translation.Get(key, values);
    private string Kind(BoardEntry entry) => T("board." + entry.Kind.ToString().ToLowerInvariant());

    internal CommerceBoardMenu(CommerceBoard board, ITranslationHelper translation, Point boardTile)
    {
        this.board = board;
        this.translation = translation;
        this.boardTile = boardTile;
        Game1.mouseCursorTransparency = 1;
        Layout();
        Reload();
    }

    private void Layout()
    {
        width = Math.Min(1176, Game1.uiViewport.Width - 40);
        height = Math.Min(820, Game1.uiViewport.Height - 36);
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        initializeUpperRightCloseButton();
        left = new Rectangle(xPositionOnScreen + 28, yPositionOnScreen + 116, width / 3 - 28, height - 146);
        right = new Rectangle(left.Right + 24, left.Y, width - left.Width - 80, left.Height);
        body = new Rectangle(right.X, right.Y + 42, right.Width - 12, right.Height - 106);
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        Layout();
        RevealSelected();
        Details();
    }

    private void Reload(BoardPage? requested = null, string? id = null)
    {
        day = Game1.Date.TotalDays;
        entries = board.Listings().ToArray();
        Switch(requested ?? (entries.Any(e => e.Page == BoardPage.Active) ? BoardPage.Active : BoardPage.Available), id);
    }

    private void Switch(BoardPage next, string? id = null)
    {
        first = 0;
        page = next;
        list.Clear();
        var visible = entries.Where(e => e.Page == next);
        void Add(IEnumerable<BoardEntry> items)
        {
            foreach (var entry in items)
                list.Add(new(entry.Title, entry, () => Select(entry)));
        }
        void Group(string label, bool open, Action toggle, IEnumerable<BoardEntry> items)
        {
            if (!items.Any())
                return;
            list.Add(new((open ? "-  " : "+  ") + T(label) + $" ({items.Count()})", null, () =>
            {
                int index = list.FindIndex(row => row.Entry is null && row.Label.Contains(T(label)));
                toggle();
                Switch(page, selected?.Id);
                first = Math.Clamp(index, 0, Math.Max(0, list.Count - ListSize));
            }));
            if (open)
                Add(items);
        }
        if (next == BoardPage.Active)
            Add(visible.OrderBy(e => e.Priority).ThenBy(e => e.Due));
        else if (next == BoardPage.Available)
        {
            Add(visible.OrderBy(e => e.Kind));
            Group("board.future", futureOpen, () => futureOpen = !futureOpen, entries.Where(e => e.Page == BoardPage.Future));
        }
        else
        {
            Group("board.unlocks", unlocksOpen, () => unlocksOpen = !unlocksOpen,
                visible.Where(e => e.Permanent && !e.Missed).OrderByDescending(e => e.Date));
            Group("board.recent", recentOpen, () => recentOpen = !recentOpen,
                visible.Where(e => !e.Permanent || e.Missed).OrderByDescending(e => e.Date));
        }
        Select(list.FirstOrDefault(row => row.Entry?.Id == id && id != null)?.Entry ?? list.FirstOrDefault(row => row.Entry != null)?.Entry);
    }

    private void RevealSelected()
    {
        int index = list.FindIndex(row => row.Entry == selected);
        first = Math.Clamp(first, Math.Max(0, index - ListSize + 1), Math.Max(0, index));
        first = Math.Min(first, Math.Max(0, list.Count - ListSize));
    }

    private void Select(BoardEntry? entry)
    {
        selected = entry;
        mode = Mode.Browse;
        portrait = entry is null ? null : board.Portrait(entry);
        if (entry != null)
            board.MarkSeen(entry, entries);
        plan = new DeliveryPlan(entry?.Goods ?? Array.Empty<DeliveryGoods>());
        RevealSelected();
        ChangeMode(Mode.Browse);
    }

    private void ChangeMode(Mode next)
    {
        mode = next;
        offset = 0;
        Details();
    }

    private string Status(BoardEntry e)
    {
        if (e.Page == BoardPage.History)
            return (e.Missed ? T("contracts.missed") : T("contracts.delivered")) + (e.Date is int date ? " · " + CommerceBoard.FormatDate(date) : "");
        if (e.Page == BoardPage.Future)
            return T("board.future");
        if (e.Waiting)
            return T("contracts.opens-on", new { date = CommerceBoard.FormatDate(e.Opens!.Value) });
        string status = Kind(e);
        if (e.Page == BoardPage.Active)
        {
            int count = e.Goods.Sum(g => Math.Max(0, g.Count - g.Held));
            status = e.Blocked != null ? T("board.blocked") : e.Ready ? T("board.ready") : T("board.short", new { count });
        }
        if (e.Due is int due)
            status += " · " + (due == day ? T("board.today") : T("board.days", new { count = due - day }));
        return status;
    }

    private int PortraitWidth => portrait == null || mode is Mode.Adjust or Mode.Cancel ? 0
        : Math.Min(selected?.Art != null ? 196 : 96, body.Width / 4);

    private void Paragraph(string text, Color color)
    {
        foreach (string part in text.Split('^', StringSplitOptions.RemoveEmptyEntries))
        {
            string wrapped = Game1.parseText(part, Game1.smallFont, Math.Max(60, body.Width - PortraitWidth - 18));
            foreach (string line in wrapped.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                rows.Add(new(line, color));
        }
    }

    private void Details()
    {
        targets.Clear();
        rows.Clear();
        buttons.Clear();
        if (selected is not BoardEntry e)
            return;
        if (mode == Mode.Cancel)
        {
            Paragraph(T("contracts.cancel-prompt"), Red);
            buttons.Add(new(T("services.back"), () => ChangeMode(Mode.Browse)));
            buttons.Add(new(T("services.confirm"), () => Execute(e.Cancel!, false)));
            return;
        }
        if (mode == Mode.Adjust)
        {
            Paragraph(T("board.choose"), Brown);
            for (int i = 0; i < e.Goods.Length; i++)
            {
                var g = e.Goods[i];
                rows.Add(new($"{g.Name}   {g.Count - plan.Remaining(i)} / {g.Count}", Brown));
                foreach (var pick in plan.Picks.Where(p => p.Line == i))
                    rows.Add(new(PickName(pick) + $"  {pick.Count}/{pick.Item.Stack}", Game1.textColor, pick.Item.QualifiedItemId, Pick: pick));
            }
            buttons.Add(new(T("board.reset"), () => { plan.Reset(); Details(); }));
            buttons.Add(new(T("services.confirm"), () => ChangeMode(Mode.Browse)));
            return;
        }
        bool history = e.Page == BoardPage.History;
        bool active = e.Page == BoardPage.Active;
        if (mode == Mode.Reward)
        {
            Paragraph(T("board.complete"), Green);
            Paragraph(e.Reward, Brown);
            buttons.Add(new(T("services.confirm"), () => Reload()));
        }
        else
        {
            Paragraph(history ? Status(e) : Kind(e) + (e.Due is int due ? " · " + T("board.due", new { date = CommerceBoard.FormatDate(due) }) : ""),
                e.Missed || (!history && e.Due == day) ? Red : Brown);
            if (e.Blocked != null)
                Paragraph(e.Blocked, Red);
            if (!history)
                Paragraph(e.Story, Game1.textColor);
            if (e.Waiting && !history)
                Paragraph(Status(e), Brown);
            if (e.Goods.Length > 0)
                Paragraph(T(history ? "board.goods" : "board.held"), Brown);
            foreach (var g in e.Goods)
            {
                int count = g.Held;
                string line = history ? $"{g.Name} ×{g.Count}" : $"{g.Name}    {count} / {g.Count}";
                if (!history && count < g.Count)
                    line += "   " + T("board.short", new { count = g.Count - count });
                rows.Add(new(line, history ? Game1.textColor : count >= g.Count ? Green : Red, g.Id, !history && count >= g.Count, Hint: g.Name));
                if (!history && g.Id is "(O)176" or "(O)184")
                    Paragraph(T(g.Id == "(O)176" ? "board.eggs" : "board.milk"), Brown);
            }
            if (active && !e.Waiting && plan.Ready)
                Paragraph(T("board.selection") + "  " + string.Join(T("commission.material-separator"),
                    plan.Picks.Where(p => p.Count > 0).Select(p => $"{PickName(p)} ×{p.Count}")), Brown);
            else if (active && e.Ready && !plan.Ready)
                Paragraph(T("board.incomplete") + " · " + T("board.adjust"), Red);
            if (!e.Missed && e.Gold > 0)
                rows.Add(new(T("market-ledger.gold", new { amount = e.Gold }), Green, "coin", Hint: T("board.payment")));
            if (!e.Missed && e.Reward.Length > 0)
                Paragraph(e.Reward, Green);
            if (e.Schedule != null)
                Paragraph(e.Schedule, Brown);
            if (e.Page == BoardPage.Available)
                buttons.Add(new(T(e.Kind == BoardKind.Contract ? "contracts.sign" : "commission.accept"),
                    e.Blocked == null ? () => Execute(e.Accept!, true) : null));
            if (active)
            {
                if (e.Cancel != null)
                    buttons.Add(new(T("board.cancel"), () => ChangeMode(Mode.Cancel)));
                if (!e.Waiting)
                {
                    buttons.Add(new(T("board.adjust"), plan.Picks.Count > 0 ? () => ChangeMode(Mode.Adjust) : null));
                    bool ready = plan.Ready && e.Blocked == null;
                    buttons.Add(new(T(ready ? "commission.deliver" : "board.incomplete"), ready ? () => Execute(() => e.Deliver!(plan), false, true) : null));
                }
            }
        }
        if (!e.Missed && e.Icons != null)
            foreach (string id in e.Icons)
                rows.Add(new(ItemRegistry.GetDataOrErrorItem(id).DisplayName, Green, id));
        offset = Math.Clamp(offset, 0, Math.Max(0, rows.Count - Capacity));
    }

    private string PickName(DeliveryPlan.Pick pick) => pick.Item.DisplayName + " · " + T("market-retail.quality-" + pick.Quality);

    private void Execute(Func<bool> action, bool accept, bool delivery = false)
    {
        if (!CommerceBoard.CanUseBoard(boardTile))
        {
            exitThisMenu();
            return;
        }
        BoardEntry entry = selected!;
        targets.Clear();
        if (day != Game1.Date.TotalDays || !action())
        {
            Game1.showRedMessage(T("board.changed"));
            Reload(page, entry.Id);
            return;
        }
        board.UpdateHistory();
        Game1.playSound(delivery && !entry.Permanent ? "coin" : "questcomplete");
        if (delivery && entry.Permanent)
        {
            ChangeMode(Mode.Reward);
            return;
        }
        if (delivery)
            Game1.showGlobalMessage(T("board.paid", new { amount = entry.Gold }));
        Reload(accept ? BoardPage.Active : null, accept ? entry.Id : null);
    }

    public override void update(GameTime time)
    {
        base.update(time);
        if (day != Game1.Date.TotalDays)
            Reload();
    }

    private void GoBack()
    {
        if (mode == Mode.Reward)
            Reload();
        else if (mode != Mode.Browse)
            ChangeMode(Mode.Browse);
        else
            exitThisMenu();
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
            GoBack();
        else if (key is Keys.Down or Keys.Up && mode == Mode.Browse)
        {
            int delta = key == Keys.Down ? 1 : -1;
            int i = list.FindIndex(row => row.Entry == selected) + delta;
            while (i >= 0 && i < list.Count && list[i].Entry == null)
                i += delta;
            if (i >= 0 && i < list.Count)
                Select(list[i].Entry);
        }
        else if (key is Keys.PageUp or Keys.PageDown)
            Scroll(false, key == Keys.PageDown ? 1 : -1);
        else
            base.receiveKeyPress(key);
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (upperRightCloseButton.containsPoint(x, y))
            exitThisMenu();
        else
            targets.FirstOrDefault(t => t.Box.Contains(x, y)).Click?.Invoke();
    }

    public override void receiveScrollWheelAction(int direction) => Scroll(left.Contains(Game1.getMousePosition(true)), -Math.Sign(direction));

    private void Scroll(bool sidebar, int delta)
    {
        if (sidebar)
            first = Math.Clamp(first + delta, 0, Math.Max(0, list.Count - ListSize));
        else
            offset = Math.Clamp(offset + delta, 0, Math.Max(0, rows.Count - Capacity));
        targets.Clear();
    }

    private void Label(SpriteBatch b, string text, Rectangle box, Color color, bool center = false, float scale = 1f)
    {
        Vector2 size = Game1.smallFont.MeasureString(text);
        float zoom = Math.Min(scale, Math.Min((box.Width - 6f) / Math.Max(1, size.X), box.Height / Math.Max(1, size.Y)));
        if (zoom < 0.8f && box.Contains(mouse))
            tooltip = text;
        Vector2 point = new(center ? box.Center.X : box.Left + 3, box.Center.Y);
        b.DrawString(Game1.smallFont, text, point, color, 0, new Vector2(center ? size.X / 2 : 0, size.Y / 2),
            Math.Max(0.1f, zoom), SpriteEffects.None, 1);
    }

    private void Control(SpriteBatch b, Rectangle box, Button button, bool highlight = false)
    {
        if (button.Click != null)
            targets.Add((box, button.Click));
        Color tint = button.Click == null ? Color.LightGray : highlight ? new Color(255, 223, 135)
            : box.Contains(mouse) ? new Color(255, 242, 182) : Color.White;
        drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), box.X, box.Y, box.Width, box.Height, tint, 0.5f, false);
        box.Inflate(-9, -4);
        Label(b, button.Label, box, button.Click == null ? Color.DimGray : Game1.textColor, true);
    }

    public override void draw(SpriteBatch b)
    {
        targets.Clear();
        tooltip = null;
        mouse = Game1.getMousePosition(true);
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.6f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        Label(b, T("services.commerce-board"), new Rectangle(left.X, yPositionOnScreen + 14, width - 56, 42), Brown, true, 1.25f);
        int tabWidth = (width - 48) / 3;
        foreach (var tab in new[] { BoardPage.Active, BoardPage.Available, BoardPage.History })
        {
            string key = tab == BoardPage.History ? "completed" : tab.ToString().ToLowerInvariant();
            string text = T("commerce-board.tab-" + key) + (tab == BoardPage.History ? "" : $"  {entries.Count(e => e.Page == tab)}");
            Control(b, new Rectangle(left.X + (int)tab * tabWidth, left.Top - 58, tabWidth - 8, 48),
                new(text, mode == Mode.Browse ? () => Switch(tab) : null), page == tab);
        }
        b.Draw(Game1.staminaRect, new Rectangle(left.Right + 9, left.Y, 3, left.Height), Brown * 0.35f);
        for (int i = 0; i < ListSize && first + i < list.Count; i++)
        {
            var line = list[first + i];
            Rectangle box = new(left.X, left.Y + i * 66, left.Width - 10, 62);
            if (mode == Mode.Browse)
                targets.Add((box, line.Click));
            if (line.Entry is not { } e)
            {
                Label(b, line.Label, box, Brown);
                continue;
            }
            if (selected == e || box.Contains(mouse))
                b.Draw(Game1.staminaRect, box, selected == e ? new Color(255, 226, 142) : Color.White * 0.3f);
            bool check = e.Page == BoardPage.History && !e.Missed || e.Ready;
            if (check)
                CommerceServicesMenu.DrawCheckMark(b, box.X + 6, box.Y + 8, 18);
            int indent = check ? 30 : 6;
            Label(b, line.Label, new Rectangle(box.X + indent, box.Y, box.Width - indent, 32), Game1.textColor);
            Label(b, Status(e), new Rectangle(box.X + 6, box.Y + 31, box.Width - 8, 30),
                e.Missed || e.Page == BoardPage.Active && e.Due == day ? Red : check ? Green : Brown, scale: 0.88f);
        }
        Scrollbar(b, left, first, ListSize, list.Count, true);
        if (selected == null)
        {
            string key = page == BoardPage.History ? "completed" : page.ToString().ToLowerInvariant();
            Label(b, T("commerce-board.empty-" + key), right, Brown, true);
        }
        else
            DrawDetails(b, selected);
        if (mode == Mode.Browse && selected is { Page: BoardPage.Active } active)
        {
            Rectangle icon = ChestBrowser.IconLeftOf(upperRightCloseButton.bounds);
            ChestBrowser.DrawIcon(b, icon, icon.Contains(mouse));
            if (icon.Contains(mouse))
                tooltip = T("board.fetch");
            targets.Add((icon, () => ChestBrowser.OpenForBoard(active.Goods, () =>
            {
                if (!CommerceBoard.CanUseBoard(boardTile))
                    return;
                Reload(BoardPage.Active, active.Id);
                Game1.activeClickableMenu = this;
            })));
        }
        upperRightCloseButton.draw(b);
        if (!string.IsNullOrEmpty(tooltip))
            drawHoverText(b, Game1.parseText(tooltip, Game1.smallFont, 360), Game1.smallFont);
        drawMouse(b);
    }

    private void Scrollbar(SpriteBatch b, Rectangle area, int start, int size, int count, bool sidebar)
    {
        if (count <= size)
            return;
        Rectangle track = new(area.Right - 6, area.Y, 6, area.Height);
        b.Draw(Game1.staminaRect, track, Brown * 0.2f);
        int length = Math.Max(16, track.Height * size / count);
        int top = track.Y + start * (track.Height - length) / (count - size);
        b.Draw(Game1.staminaRect, new Rectangle(track.X, top, 6, length), Brown * 0.8f);
        track.Inflate(4, 0);
        targets.Add((track, () => Scroll(sidebar, mouse.Y < top ? -size : size)));
    }

    private void DrawDetails(SpriteBatch b, BoardEntry e)
    {
        Label(b, e.Title, new Rectangle(right.X, right.Y, right.Width, 40), Game1.textColor, false, 1.15f);
        int inset = 0;
        if (portrait != null && mode is Mode.Browse or Mode.Reward)
        {
            bool full = e.Art != null;
            Rectangle source = full ? portrait.Bounds : new Rectangle(0, 0, 64, 64);
            int space = PortraitWidth;
            float zoom = Math.Min((float)space / source.Width, (float)body.Height / source.Height);
            int w = (int)(source.Width * zoom);
            int h = (int)(source.Height * zoom);
            b.Draw(portrait, new Rectangle(body.X, body.Y, w, h), source, Color.White);
            inset = w + 10;
        }
        for (int i = 0; i < Capacity && i + offset < rows.Count; i++)
        {
            Row row = rows[i + offset];
            Rectangle box = new(body.X + inset, body.Y + i * RowSize, body.Width - inset, RowSize);
            if (row.Icon == "coin")
            {
                b.Draw(Game1.mouseCursors, new Rectangle(box.X, box.Center.Y - 14, 28, 28), new Rectangle(193, 373, 9, 10), Color.White);
                if (box.Contains(mouse))
                    tooltip = row.Hint;
                box.X += 38;
                box.Width -= 38;
            }
            else if (row.Icon is string id)
            {
                var data = ItemRegistry.GetDataOrErrorItem(id);
                if (box.Contains(mouse))
                    tooltip = (row.Hint ?? data.DisplayName) + "\n" + data.Description;
                b.Draw(data.GetTexture(), new Rectangle(box.X, box.Center.Y - 16, 32, 32), data.GetSourceRect(), Color.White);
                box.X += 38;
                box.Width -= 38;
            }
            if (row.Check)
            {
                box.Width -= 26;
                CommerceServicesMenu.DrawCheckMark(b, box.Right + 4, box.Center.Y - 9, 18);
            }
            if (row.Pick is { } pick)
            {
                box.Width -= 86;
                foreach (int delta in new[] { -1, 1 })
                    Control(b, new Rectangle(box.Right + (delta == 1 ? 44 : 2), box.Y, 40, RowSize - 2), new(delta == 1 ? "+" : "-", () =>
                    {
                        plan.Adjust(pick, delta * (Game1.oldKBState.IsKeyDown(Keys.LeftShift) ? pick.Item.Stack : 1));
                        Details();
                    }));
            }
            Label(b, row.Text, box, row.Color);
        }
        Scrollbar(b, right with { Y = body.Y, Height = body.Height }, offset, Capacity, rows.Count, false);
        if (buttons.Count == 0)
            return;
        int buttonWidth = Math.Min(235, (right.Width + 6) / buttons.Count);
        for (int i = 0; i < buttons.Count; i++)
            Control(b, new Rectangle(right.Right + 6 - buttonWidth * (buttons.Count - i), right.Bottom - 50, buttonWidth - 6, 50),
                buttons[i], i == buttons.Count - 1);
    }
}
