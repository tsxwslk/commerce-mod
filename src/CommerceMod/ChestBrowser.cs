using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.GameData.Buildings;
using StardewValley.Menus;
using StardewValley.Network;
using StardewValley.Objects;
using StardewValley.TokenizableStrings;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class ChestBrowser
{
    private const int PageSize = 8;
    private static ChestBrowser instance = null!;
    private readonly ITranslationHelper translation;
    private Entry? openedChest;
    private NetMutex? openedMutex;
    private int openedPage;
    private Action? returnToBoard;
    private IClickableMenu? listMenu;

    private sealed record Entry(GameLocation Location, Point Tile, Item Source, string Name, string Area,
        NetMutex Mutex, Action Open, Func<bool> StillPresent, Chest? Chest = null, Object? AutoGrabber = null)
    {
        internal bool IsPresent => (Location.ParentBuilding is not { } building
                || (building.GetParentLocation()?.buildings.Contains(building) == true && building.GetIndoors() == Location))
            && StillPresent();

        internal bool Matches(IClickableMenu? menu) => menu switch
        {
            ItemGrabMenu grab when Chest is not null => ReferenceEquals(grab.ItemsToGrabMenu?.actualInventory, Chest.GetItemsForPlayer())
                || ReferenceEquals(grab.ItemsToGrabMenu?.actualInventory, Chest.Items),
            ItemGrabMenu grab => ReferenceEquals(grab.context, Source),
            ShopMenu shop => ReferenceEquals(shop.source, Source),
            _ => false
        };
    }

    internal ChestBrowser(IModHelper helper)
    {
        translation = helper.Translation;
        helper.Events.Display.MenuChanged += (_, e) =>
        {
            bool returning = e.OldMenu == listMenu || IsBrowsing(e.OldMenu);
            if (openedChest is not null && !IsBrowsing(e.NewMenu))
                Release();
            if (returnToBoard is not null && e.NewMenu != listMenu && !IsBrowsing(e.NewMenu))
            {
                Action resume = returnToBoard;
                returnToBoard = null;
                if (returning && e.NewMenu is null && CanBrowse)
                    resume();
            }
            if (e.NewMenu != listMenu)
                listMenu = null;
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            returnToBoard = null;
            listMenu = null;
            Release();
        };
        helper.Events.GameLoop.UpdateTicking += (_, _) => ValidateOpenChest();
    }

    internal void Register(string modId)
    {
        instance = this;
        var harmony = new Harmony(modId);
        foreach (Type menuType in new[] { typeof(GameMenu), typeof(ItemGrabMenu), typeof(ShopMenu) })
        {
            harmony.Patch(AccessTools.DeclaredMethod(menuType, nameof(IClickableMenu.draw), new[] { typeof(SpriteBatch) }),
                postfix: new HarmonyMethod(typeof(ChestBrowser), nameof(DrawButton)));
            harmony.Patch(AccessTools.DeclaredMethod(menuType, nameof(IClickableMenu.receiveLeftClick)),
                prefix: new HarmonyMethod(typeof(ChestBrowser), nameof(ClickButton)));
            harmony.Patch(AccessTools.DeclaredMethod(menuType, nameof(IClickableMenu.receiveGamePadButton)),
                prefix: new HarmonyMethod(typeof(ChestBrowser), nameof(PressGamePadButton)));
        }
        harmony.Patch(AccessTools.DeclaredMethod(typeof(NetMutex), nameof(NetMutex.Update), new[] { typeof(FarmerCollection) }),
            prefix: new HarmonyMethod(typeof(ChestBrowser), nameof(KeepRemoteLock)));
    }

    private static bool CanBrowse => Context.IsWorldReady && Context.IsMainPlayer && !Game1.eventUp;

    private bool IsBrowsing(IClickableMenu? menu) => openedChest?.Matches(menu) == true;

    private static bool IsInventory(IClickableMenu menu) => !GameMenu.forcePreventClose
        && menu is GameMenu inventory && inventory.currentTab == GameMenu.inventoryTab && !inventory.invisible;

    private static Rectangle? GetButton(IClickableMenu menu)
    {
        if (IsInventory(menu) && menu is GameMenu inventory)
        {
            Rectangle lastTab = inventory.tabs[^1].bounds;
            return new Rectangle(lastTab.Right + 12, lastTab.Y + 8, 128, 42);
        }
        if (menu is ItemGrabMenu grab && instance.IsBrowsing(menu))
        {
            int top = Math.Max(0, grab.ItemsToGrabMenu.yPositionOnScreen - 46);
            return new Rectangle(grab.ItemsToGrabMenu.xPositionOnScreen + grab.ItemsToGrabMenu.width / 2 - 113,
                top, 226, 40);
        }
        if (menu is ShopMenu shop && instance.IsBrowsing(menu))
            return new Rectangle(shop.xPositionOnScreen + shop.width / 2 - 113, Math.Max(0, shop.yPositionOnScreen - 44), 226, 40);
        return null;
    }

    private static void DrawButton(IClickableMenu __instance, SpriteBatch b)
    {
        if (!CanBrowse || Game1.activeClickableMenu != __instance || GetButton(__instance) is not Rectangle box)
            return;

        bool hovered = box.Contains(Game1.getMousePosition(ui_scale: true));
        string label = instance.translation.Get(IsInventory(__instance) ? "chest-browser.title" : "chest-browser.switch");
        if (Game1.options.gamepadControls)
            label = instance.translation.Get("chest-browser.gamepad", new { label });
        IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60),
            box.X, box.Y, box.Width, box.Height, hovered ? new Color(255, 238, 174) : Color.White, 0.55f, drawShadow: false);
        Vector2 size = Game1.smallFont.MeasureString(label);
        b.DrawString(Game1.smallFont, label, box.Center.ToVector2(), Game1.textColor, 0f, size / 2,
            Math.Min(1f, (box.Width - 20f) / Math.Max(1f, size.X)), SpriteEffects.None, 1f);
        if (hovered)
            __instance.drawMouse(b, ignore_transparency: true);
    }

    private static bool ClickButton(IClickableMenu __instance, int x, int y)
    {
        if (!CanBrowse || Game1.activeClickableMenu != __instance || GetButton(__instance) is not Rectangle box
            || !box.Contains(x, y))
            return true;

        instance.OpenFrom(__instance);
        return false;
    }

    private static bool PressGamePadButton(IClickableMenu __instance, Buttons __0)
    {
        if (__0 != Buttons.Y || !CanBrowse || Game1.activeClickableMenu != __instance || GetButton(__instance) is null)
            return true;

        instance.OpenFrom(__instance);
        return false;
    }

    private void OpenFrom(IClickableMenu menu)
    {
        if (!menu.readyToClose())
        {
            Game1.playSound("cancel");
            return;
        }

        int page = IsBrowsing(menu) ? openedPage : 0;
        Release();
        ShowList(page);
        Game1.playSound("bigSelect");
    }

    internal static void OpenForBoard(Action resume)
    {
        if (!CanBrowse)
            return;
        instance.returnToBoard = resume;
        instance.ShowList(0);
    }

    private void ShowList(int page, string? status = null)
    {
        Entry[] entries = FindChests();
        int lastPage = Math.Max(0, (entries.Length - 1) / PageSize);
        page = Math.Clamp(page, 0, lastPage);
        var options = entries.Skip(page * PageSize).Take(PageSize).Select(entry =>
            new CommerceServicesMenu.Option(
                entry.Area,
                () => OpenChest(entry, page),
                Tint: entry.Chest?.playerChoiceColor.Value is Color color && color != Color.Black
                    ? Color.Lerp(Color.White, color, 0.24f) : null,
                Subtitle: translation.Get("chest-browser.entry", new
                {
                    chest = entry.Name, x = entry.Tile.X, y = entry.Tile.Y
                }))).ToList();

        if (page > 0)
            options.Add(new(translation.Get("services.previous-page"), () => ShowList(page - 1)));
        if (page < lastPage)
            options.Add(new(translation.Get("services.next-page"), () => ShowList(page + 1)));

        string title = lastPage == 0 ? translation.Get("chest-browser.title")
            : translation.Get("chest-browser.page", new { page = page + 1, total = lastPage + 1 });
        if (status is null && entries.Length == 0)
            status = translation.Get("chest-browser.empty");
        Game1.activeClickableMenu = listMenu = new CommerceServicesMenu(title, translation.Get("services.back"),
            returnToBoard ?? (() => Game1.activeClickableMenu = new GameMenu(GameMenu.inventoryTab, playOpeningSound: false)),
            options.ToArray(), status);
    }

    private static Entry[] FindChests()
    {
        var locations = new HashSet<GameLocation>();
        var entries = new List<Entry>();
        var shops = FarmShop.GetBuildings(Game1.getFarm()).Select(FarmShop.GetInterior).OfType<GameLocation>().ToHashSet();
        bool AddLocation(GameLocation location)
        {
            if (!locations.Add(location) || location.ParentBuilding?.isUnderConstruction(ignoreUpgrades: true) == true)
                return true;

            string area = location.DisplayName;
            if (location.ParentBuilding is { } building)
                area = instance.GetBuildingLabel(building, area);

            foreach (var (tile, item) in location.objects.Pairs)
            {
                bool IsObjectPresent() => location.objects.TryGetValue(tile, out var placed) && ReferenceEquals(placed, item);
                if (item is Chest { SpecialChestType: Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest
                    or Chest.SpecialChestTypes.JunimoChest or Chest.SpecialChestTypes.AutoLoader
                    or Chest.SpecialChestTypes.MiniShippingBin } chest && chest.playerChest.Value && !chest.giftbox.Value)
                {
                    entries.Add(new Entry(location, tile.ToPoint(), chest, chest.DisplayName, area, chest.GetMutex(),
                        chest.ShowMenu, IsObjectPresent, chest));
                }
                else if (item.QualifiedItemId == "(BC)165" && item.heldObject.Value is Chest collector)
                {
                    entries.Add(new Entry(location, tile.ToPoint(), item, item.DisplayName, area, collector.GetMutex(),
                        () => OpenCollector(collector), () => IsObjectPresent() && ReferenceEquals(item.heldObject.Value, collector),
                        collector, item));
                }
                else if (item.IsSprinkler() && item.heldObject.Value is { QualifiedItemId: "(O)913" } enricher
                    && enricher.heldObject.Value is Chest fertilizer)
                {
                    entries.Add(new Entry(location, tile.ToPoint(), enricher, enricher.DisplayName, area, fertilizer.GetMutex(),
                        fertilizer.ShowMenu, () => IsObjectPresent() && ReferenceEquals(item.heldObject.Value, enricher)
                            && ReferenceEquals(enricher.heldObject.Value, fertilizer), fertilizer));
                }
            }

            if (location.GetFridge() is Chest fridge && location.GetFridgePosition() is Point tilePosition)
                entries.Add(new Entry(location, tilePosition, fridge, instance.translation.Get("chest-browser.fridge"),
                    area, fridge.GetMutex(), fridge.ShowMenu, () => ReferenceEquals(location.GetFridge(), fridge), fridge));

            foreach (StorageFurniture furniture in location.furniture.OfType<StorageFurniture>())
                entries.Add(new Entry(location, furniture.TileLocation.ToPoint(), furniture, furniture.DisplayName,
                    area, furniture.mutex, furniture.ShowMenu, () => location.furniture.Contains(furniture)));

            foreach (Building placedBuilding in location.buildings)
            {
                if (placedBuilding.isUnderConstruction())
                    continue;

                var tile = new Point(placedBuilding.tileX.Value, placedBuilding.tileY.Value);
                string buildingArea = instance.GetBuildingLabel(placedBuilding, area);
                foreach (Chest buildingChest in placedBuilding.buildingChests)
                {
                    bool isJunimoHut = placedBuilding is JunimoHut hut && ReferenceEquals(hut.GetOutputChest(), buildingChest);
                    BuildingChestType? type = placedBuilding.GetBuildingChestData(buildingChest.Name)?.Type;
                    if (!isJunimoHut && type is not (BuildingChestType.Chest or BuildingChestType.Collect))
                        continue;

                    string name = instance.translation.Get(isJunimoHut || type == BuildingChestType.Collect
                        ? "chest-browser.output" : "chest-browser.building-chest");
                    void Open()
                    {
                        if (isJunimoHut)
                            buildingChest.ShowMenu();
                        else if (type == BuildingChestType.Chest)
                            placedBuilding.PerformBuildingChestAction(buildingChest.Name, Game1.player);
                        else
                            OpenOutput(buildingChest);
                    }
                    entries.Add(new Entry(location, tile, buildingChest, name, buildingArea, buildingChest.GetMutex(), Open,
                        () => location.buildings.Contains(placedBuilding) && placedBuilding.buildingChests.Contains(buildingChest),
                        buildingChest));
                }
            }
            return true;
        }

        Utility.ForEachLocation(AddLocation, includeGenerated: true);
        AddLocation(Game1.currentLocation);
        return entries.OrderBy(entry => entry.Location != Game1.currentLocation)
            .ThenByDescending(entry => shops.Contains(entry.Location))
            .ThenBy(entry => entry.Area)
            .ThenBy(entry => entry.Location.NameOrUniqueName)
            .ThenBy(entry => entry.Tile.Y)
            .ThenBy(entry => entry.Tile.X)
            .ToArray();
    }

    private string GetBuildingLabel(Building building, string fallback)
    {
        string name = TokenParser.ParseText(building.GetData()?.Name) ?? fallback;
        return translation.Get("chest-browser.building", new { name, x = building.tileX.Value, y = building.tileY.Value });
    }

    private static void OpenOutput(Chest chest)
    {
        Game1.activeClickableMenu = new ItemGrabMenu(chest.Items, reverseGrab: false, showReceivingMenu: true,
            InventoryMenu.highlightAllItems, null, null, (item, who) =>
            {
                if (who.couldInventoryAcceptThisItem(item))
                {
                    chest.Items.Remove(item);
                    chest.clearNulls();
                }
            }, canBeExitedWithKey: true, showOrganizeButton: true, source: ItemGrabMenu.source_chest, context: chest);
    }

    private static void OpenCollector(Chest chest)
    {
        Game1.activeClickableMenu = new ItemGrabMenu(chest.Items, reverseGrab: false, showReceivingMenu: true,
            InventoryMenu.highlightAllItems, chest.grabItemFromInventory, null, chest.grabItemFromChest,
            canBeExitedWithKey: true, showOrganizeButton: true, source: ItemGrabMenu.source_chest, context: chest);
    }

    private void OpenChest(Entry entry, int page)
    {
        if (!entry.IsPresent)
        {
            ShowList(page, translation.Get("chest-browser.missing"));
            return;
        }
        NetMutex mutex = entry.Mutex;
        if (!mutex.IsLocked())
        {
            mutex.RequestLock();
            // The host owns the lock request, even when the chest's location isn't ticking.
            mutex.Update(Game1.getOnlineFarmers());
            if (mutex.IsLockHeld())
            {
                openedChest = entry;
                openedMutex = mutex;
                openedPage = page;
                try
                {
                    entry.Open();
                    if (IsBrowsing(Game1.activeClickableMenu))
                    {
                        Game1.playSound("openChest");
                        return;
                    }
                }
                finally
                {
                    if (!IsBrowsing(Game1.activeClickableMenu))
                        Release();
                }
            }
        }
        ShowList(page, translation.Get("chest-browser.busy"));
    }

    private void ValidateOpenChest()
    {
        if (openedChest is null)
            return;
        if (!IsBrowsing(Game1.activeClickableMenu))
            Release();
        else if (!openedChest.IsPresent || openedMutex?.IsLockHeld() != true)
        {
            IClickableMenu menu = Game1.activeClickableMenu;
            if (menu is ShopMenu { heldItem: Item held } shop)
            {
                shop.heldItem = null;
                Utility.CollectOrDrop(held);
            }
            menu.emergencyShutDown();
            Release();
            ShowList(openedPage, translation.Get("chest-browser.missing"));
        }
        else
            UpdateCollectorIndicator(openedChest);
    }

    private void Release()
    {
        Entry? entry = openedChest;
        NetMutex? mutex = openedMutex;
        openedChest = null;
        openedMutex = null;
        if (Game1.player is not null && mutex?.IsLockHeld() == true)
        {
            mutex.ReleaseLock();
            mutex.Update(Game1.getOnlineFarmers());
            if (entry?.IsPresent == true)
            {
                if (entry.Source is StorageFurniture furniture)
                    furniture.OnMenuClose();
                else if (entry.Chest is { SpecialChestType: Chest.SpecialChestTypes.AutoLoader } loader)
                {
                    loader.CheckAutoLoad(Game1.player);
                    mutex.Update(Game1.getOnlineFarmers());
                }
            }
        }
        if (entry is not null)
            UpdateCollectorIndicator(entry);
    }

    private static void UpdateCollectorIndicator(Entry entry)
    {
        if (entry.AutoGrabber is Object collector && entry.Chest is Chest contents
            && ReferenceEquals(collector.heldObject.Value, contents))
            collector.showNextIndex.Value = !contents.isEmpty();
    }

    private static void KeepRemoteLock(NetMutex __instance, ref FarmerCollection farmers)
    {
        // A regular chest normally releases the lock when its owner leaves its map.
        if (ReferenceEquals(instance.openedMutex, __instance))
            farmers = Game1.getOnlineFarmers();
    }
}
