using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;

namespace CommerceMod;

internal sealed partial class ChestBrowser
{
    private sealed class ChestMenu : IClickableMenu
    {
        private enum Category { All, Farm, Home, Shops, Dining, Animals, Other }
        private sealed record Card(Entry Entry, Category Group, string Capacity, Item[] Items, int Needed);
        private sealed record Result(Card Card, Item[] Preview, int HighlightCount, int FirstQuantity);

        private readonly ChestBrowser owner;
        private readonly DeliveryGoods[] goods;
        private readonly int returnTab;
        private readonly TextBox search = new(null, null, Game1.smallFont, Game1.textColor)
            { Text = "", textLimit = 48, limitWidth = false };
        private readonly string[] labels;
        private readonly List<Result> results = new();
        private Card[] cards = Array.Empty<Card>();
        private Category category;
        private string query = "";
        private string? status;
        private Rectangle grid, track, input, clear, back;
        private int columns, rows, firstRow, tabWidth;
        private int? dragOffset;
        private int MaxRow => Math.Max(0, (results.Count + columns - 1) / columns - rows);
        private int Start => firstRow * columns;
        private int Visible => Math.Min(results.Count - Start, columns * rows);
        private string T(string key, object? values = null) => owner.translation.Get("chest-browser." + key, values);

        internal ChestMenu(ChestBrowser owner, DeliveryGoods[] goods, int? returnTab = null)
        {
            this.owner = owner;
            this.goods = goods;
            this.returnTab = returnTab ?? GameMenu.inventoryTab;
            labels = Enum.GetNames<Category>().Select(name => T(name.ToLowerInvariant())).ToArray();
        }

        private static Category GroupOf(Entry entry)
        {
            if (FarmShop.IsShop(entry.Site))
                return Category.Shops;
            if (FarmRestaurant.IsDiningBuilding(entry.Site))
                return Category.Dining;
            return entry.Location switch
            {
                AnimalHouse => Category.Animals,
                FarmHouse or IslandFarmHouse or Cellar => Category.Home,
                Farm or Shed => Category.Farm,
                _ when entry.Location.IsGreenhouse || entry.Site?.GetParentLocation() is Farm => Category.Farm,
                _ => Category.Other
            };
        }

        internal void Refresh(Entry[] entries, string? message)
        {
            Blur();
            Layout();
            // Re-evaluate outstanding lines after each transfer, including accepted substitutes.
            var plan = new DeliveryPlan(goods);
            var missing = goods.Where((_, i) => plan.Remaining(i) > 0).ToArray();
            bool Needed(Item item) => missing.Any(line => line.Accepts(item));
            cards = entries.Select(entry =>
            {
                var items = entry.Contents.Where(item => item != null && item.Stack > 0)
                    .OrderByDescending(Needed).ToArray();
                string capacity = entry.Chest != null ? $"{items.Length}/{entry.Chest.GetActualCapacity()}"
                    : T("count", new { count = items.Sum(item => item.Stack) });
                return new Card(entry, GroupOf(entry), capacity, items, items.TakeWhile(Needed).Count());
            }).OrderByDescending(card => card.Needed > 0).ToArray();
            Filter(reset: false);
            status = message;
            Game1.mouseCursorTransparency = 1f;
        }

        private void Filter(bool reset = true)
        {
            query = search.Text.Trim();
            bool Matches(string name) => name.Contains(query, StringComparison.OrdinalIgnoreCase);
            results.Clear();
            foreach (Card card in cards)
            {
                if (category != Category.All && card.Group != category)
                    continue;
                var entry = card.Entry;
                var matches = query.Length == 0 ? Array.Empty<Item>()
                    : card.Items.Where(item => Matches(item.DisplayName) || Matches(item.Name)).ToArray();
                if (matches.Length == 0 && !Matches(entry.Area) && !Matches(entry.Name) && !Matches(entry.Source.Name))
                    continue;
                int highlighted = matches.Length > 0 ? matches.Length : card.Needed;
                var preview = matches.Length == 0 ? card.Items.Take(18).ToArray()
                    : matches.Concat(card.Items).Distinct<Item>(ReferenceEqualityComparer.Instance).Take(18).ToArray();
                int quantity = highlighted == 0 ? 0 : (matches.Length == 0 ? card.Items.Take(card.Needed) : matches)
                    .Where(item => item.QualifiedItemId == preview[0].QualifiedItemId).Sum(item => item.Stack);
                results.Add(new Result(card, preview, highlighted, quantity));
            }
            status = null;
            firstRow = reset ? 0 : Math.Min(firstRow, MaxRow);
            if (Game1.options.SnappyMenus && !search.Selected)
                snapToDefaultClickableComponent();
        }

        private void Layout()
        {
            width = Math.Min(1220, Game1.uiViewport.Width - 40);
            height = Math.Min(854, Game1.uiViewport.Height - 36);
            xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
            yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
            initializeUpperRightCloseButton();
            int x = xPositionOnScreen + 28;
            int y = yPositionOnScreen + 20;
            back = new Rectangle(x, y, 104, 46);
            int inputWidth = Math.Min(420, width * 2 / 5);
            input = new Rectangle(xPositionOnScreen + width - 58 - inputWidth, y, inputWidth, 46);
            clear = new Rectangle(input.Right - 42, y, 42, 46);
            search.X = input.X;
            search.Y = input.Y;
            search.Width = input.Width - clear.Width;
            search.Height = input.Height;
            tabWidth = (width - 52) / labels.Length;
            grid = new Rectangle(x, y + 108, width - 84, Math.Max(100, height - 158));
            track = new Rectangle(grid.Right + 4, grid.Y, 24, grid.Height - 4);
            int previousStart = Start;
            columns = Math.Clamp(grid.Width / 210, 1, 5);
            rows = Math.Clamp(grid.Height / 104, 1, 6);
            firstRow = Math.Min(previousStart / columns, MaxRow);
            dragOffset = null;
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            Layout();
            if (Game1.options.SnappyMenus && !search.Selected)
                snapToDefaultClickableComponent();
        }

        private Rectangle Tab(int i) => new(grid.X + i * tabWidth, grid.Y - 54, tabWidth - 4, 46);
        private Rectangle Cell(int i) => new(grid.X + i % columns * (grid.Width / columns),
            grid.Y + i / columns * (grid.Height / rows), grid.Width / columns - 6, grid.Height / rows - 6);

        private Rectangle Thumb()
        {
            int length = Math.Max(36, track.Height * rows / (rows + MaxRow));
            int y = track.Y + firstRow * (track.Height - length) / Math.Max(1, MaxRow);
            return new Rectangle(track.X, y, track.Width, length);
        }

        internal void Blur()
        {
            search.Selected = false;
            dragOffset = null;
        }

        public override void update(GameTime time)
        {
            base.update(time);
            if (query != search.Text.Trim())
                Filter();
        }

        private void Back()
        {
            Blur();
            if (owner.returnToBoard is Action resume)
            {
                owner.returnToBoard = null;
                resume();
            }
            else
                Game1.activeClickableMenu = new GameMenu(returnTab, playOpeningSound: false);
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            if (input.Contains(x, y))
            {
                search.Selected = true;
                if (clear.Contains(x, y))
                {
                    search.Text = "";
                    Filter();
                }
                return;
            }
            Blur();
            if (back.Contains(x, y))
            {
                Back();
                return;
            }
            if (MaxRow > 0 && track.Contains(x, y))
            {
                Rectangle thumb = Thumb();
                dragOffset = thumb.Contains(x, y) ? y - thumb.Y : thumb.Height / 2;
                leftClickHeld(x, y);
                return;
            }
            for (int i = 0; i < labels.Length; i++)
            {
                if (!Tab(i).Contains(x, y))
                    continue;
                category = (Category)i;
                Filter();
                Game1.playSound("smallSelect");
                return;
            }
            for (int i = 0; i < Visible; i++)
            {
                if (!Cell(i).Contains(x, y))
                    continue;
                owner.OpenChest(results[Start + i].Card.Entry);
                return;
            }
            base.receiveLeftClick(x, y, playSound);
        }

        public override void leftClickHeld(int x, int y)
        {
            if (dragOffset is int offset)
            {
                int distance = track.Height - Thumb().Height;
                float progress = Math.Clamp((y - offset - track.Y) / (float)distance, 0, 1);
                firstRow = (int)Math.Round(progress * MaxRow);
            }
        }

        public override void releaseLeftClick(int x, int y) => dragOffset = null;
        public override void receiveScrollWheelAction(int direction) => Scroll(-Math.Sign(direction));

        private void Scroll(int delta)
        {
            firstRow = Math.Clamp(firstRow + delta, 0, MaxRow);
            if (Game1.options.SnappyMenus && !search.Selected)
                Snap(Math.Min(currentlySnappedComponent?.myID ?? 0, Visible - 1));
        }

        public override void receiveKeyPress(Keys key)
        {
            if (search.Selected)
            {
                if (key is Keys.Escape or Keys.Enter)
                    Blur();
                return;
            }
            if (key == Keys.Escape)
                Back();
            else if (key is Keys.PageUp or Keys.PageDown)
                Scroll(key == Keys.PageUp ? -rows : rows);
            else
                base.receiveKeyPress(key);
        }

        public override void snapToDefaultClickableComponent() => Snap(Visible > 0 ? 0 : -1 - (int)category);

        private void Snap(int index)
        {
            currentlySnappedComponent = new ClickableComponent(index < 0 ? Tab(-index - 1) : Cell(index), "") { myID = index };
            snapCursorToCurrentSnappedComponent();
        }

        public override void applyMovementKey(int direction)
        {
            if (search.Selected)
                return;
            int index = currentlySnappedComponent?.myID ?? 0;
            if (index < 0)
            {
                if (direction == 2 && Visible > 0)
                    Snap(0);
                else if (direction is 1 or 3)
                    Snap(Math.Clamp(index + (direction == 1 ? -1 : 1), -labels.Length, -1));
                return;
            }
            int target = Start + index + (direction switch { 0 => -columns, 1 => 1, 2 => columns, _ => -1 });
            if (target < 0)
                Snap(-1 - (int)category);
            else if (target < results.Count)
            {
                firstRow = Math.Clamp(firstRow, Math.Max(0, target / columns - rows + 1), target / columns);
                Snap(target - Start);
            }
        }

        public override void draw(SpriteBatch b)
        {
            Point mouse = Game1.getMousePosition(true);
            b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.6f);
            drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
            Panel(b, back, back.Contains(mouse) ? Color.LightYellow : Color.White);
            Text(b, owner.translation.Get("services.back"), back, Game1.textColor);
            Rectangle title = new(back.Right + 6, back.Y, input.Left - back.Right - 12, back.Height);
            Text(b, status ?? $"{T("title")}  {results.Count}/{cards.Length}", title, status == null ? Game1.textColor : Color.DarkRed);
            Panel(b, input, search.Selected ? Color.LightYellow : Color.White);
            bool hint = !search.Selected && search.Text.Length == 0;
            string text = hint ? T("search") : search.Text;
            if (search.Selected && Game1.currentGameTime.TotalGameTime.TotalMilliseconds % 1000 < 500)
                text += "|";
            Text(b, text, new Rectangle(input.X + 10, input.Y, input.Width - 56, input.Height), Game1.textColor * (hint ? 0.65f : 1f), left: true);
            if (search.Text.Length > 0)
                Text(b, "×", clear, clear.Contains(mouse) ? Color.DarkRed : Game1.textColor);
            for (int i = 0; i < labels.Length; i++)
            {
                Rectangle tab = Tab(i);
                Panel(b, tab, i == (int)category ? new Color(255, 219, 133) : tab.Contains(mouse) ? Color.LightYellow : Color.White);
                Text(b, labels[i], tab, Game1.textColor);
            }
            if (MaxRow > 0)
            {
                b.Draw(Game1.staminaRect, track, Game1.textColor * 0.18f);
                b.Draw(Game1.staminaRect, Thumb(), Game1.textColor * (track.Contains(mouse) || dragOffset != null ? 0.9f : 0.65f));
            }
            if (results.Count == 0)
                Text(b, T(cards.Length == 0 ? "empty" : "no-results"), grid, Game1.textColor);
            Result? hovered = null;
            for (int i = 0; i < Visible; i++)
            {
                Result result = results[Start + i];
                Rectangle box = Cell(i);
                bool focus = box.Contains(mouse) && dragOffset == null;
                DrawCard(b, result, box, focus);
                if (focus)
                    hovered = result;
            }
            upperRightCloseButton.draw(b);
            if (hovered != null)
                DrawPreview(b, hovered, mouse);
            drawMouse(b);
        }

        private void DrawCard(SpriteBatch b, Result result, Rectangle box, bool focus)
        {
            Card card = result.Card;
            Entry entry = card.Entry;
            bool busy = entry.Mutex.IsLocked();
            bool empty = card.Items.Length == 0;
            Color background = busy ? Color.LightGray : card.Needed > 0 ? new Color(204, 255, 185)
                : empty ? new Color(226, 223, 212) : Color.White;
            Panel(b, box, focus ? Color.LightYellow : background);
            Color ink = empty && !focus ? Game1.textColor * 0.65f : Game1.textColor;
            Color tint = entry.Chest?.playerChoiceColor.Value is Color dye && dye != Color.Black ? dye : Color.White;
            entry.Source.drawInMenu(b, new Vector2(box.Left + 3, box.Center.Y - 32), 0.78f, empty ? 0.65f : 1f,
                1f, StackDrawType.Hide, tint, drawShadow: false);
            int x = box.X + 67;
            int w = box.Width - 78;
            Text(b, entry.Area, new Rectangle(x, box.Center.Y - 43, w, 28), ink, left: true);
            Text(b, entry.Name, new Rectangle(x, box.Center.Y - 15, w, 28), ink, left: true);
            var line = new Rectangle(x, box.Center.Y + 14, w, 28);
            if (result.HighlightCount > 0 && !busy)
            {
                Item first = result.Preview[0];
                int split = line.X + w / 2;
                first.drawInMenu(b, new Vector2(split - 20, line.Center.Y - 32), 0.42f, 1f, 1f, StackDrawType.Hide, Color.White, false);
                Text(b, $"×{result.FirstQuantity}", new Rectangle(split + 25, line.Y, w - w / 2 - 25, line.Height), Color.DarkGreen);
                line.Width = w / 2;
            }
            Text(b, busy ? T("occupied") : card.Capacity, line, busy ? Color.DarkRed : ink, left: true);
        }

        private void DrawPreview(SpriteBatch b, Result result, Point mouse)
        {
            Card card = result.Card;
            Entry entry = card.Entry;
            const int step = 56;
            int count = result.Preview.Length;
            int w = Math.Min(368, Game1.uiViewport.Width - 16);
            int h = 90 + ((count + 5) / 6) * step + (card.Items.Length > count ? 30 : 0);
            int x = mouse.X + 24 + w < Game1.uiViewport.Width ? mouse.X + 24 : Math.Max(8, mouse.X - w - 20);
            int y = Math.Clamp(mouse.Y - 12, 8, Math.Max(8, Game1.uiViewport.Height - h - 8));
            Panel(b, new Rectangle(x, y, w, h), Color.White);
            Text(b, entry.Area, new Rectangle(x + 12, y + 12, w - 24, 30), Game1.textColor);
            string location = T("entry", new { chest = entry.Name, x = entry.Tile.X, y = entry.Tile.Y });
            Text(b, location, new Rectangle(x + 12, y + 42, w - 24, 30), Game1.textColor);
            for (int i = 0; i < count; i++)
            {
                Rectangle slot = new(x + 16 + i % 6 * step, y + 76 + i / 6 * step, step - 2, step - 2);
                bool highlight = i < result.HighlightCount;
                b.Draw(Game1.staminaRect, slot, highlight ? Color.Goldenrod * 0.6f : Game1.textColor * 0.1f);
                result.Preview[i].drawInMenu(b, slot.Center.ToVector2() - new Vector2(32), 0.72f, 1f, 1f, StackDrawType.Draw, Color.White, false);
            }
            if (card.Items.Length > count)
                Text(b, $"+{card.Items.Length - count}", new Rectangle(x, y + h - 42, w, 30), Game1.textColor);
        }

        private static void Panel(SpriteBatch b, Rectangle rect, Color color) =>
            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), rect.X, rect.Y,
                rect.Width, rect.Height, color, 0.5f, drawShadow: false);

        private static void Text(SpriteBatch b, string text, Rectangle rect, Color color, bool left = false)
        {
            Vector2 size = Game1.smallFont.MeasureString(text);
            float scale = Math.Min(1f, Math.Min((rect.Width - 6f) / Math.Max(1, size.X), rect.Height / Math.Max(1, size.Y)));
            Vector2 point = new(left ? rect.Left + 3 : rect.Center.X, rect.Center.Y);
            b.DrawString(Game1.smallFont, text, point, color, 0, new Vector2(left ? 0 : size.X / 2, size.Y / 2),
                scale, SpriteEffects.None, 1f);
        }
    }
}
