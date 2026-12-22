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

internal sealed partial class ChestBrowser
{
    private const int IconSize = 48;
    private const int ExitGap = 16;
    private static ChestBrowser instance = null!;
    private readonly ITranslationHelper translation;
    private Item? chestIcon;
    private Entry? openedChest;
    private NetMutex? openedMutex;
    private Action? returnToBoard;
    private ChestMenu? listMenu;

    private sealed record Entry(GameLocation Location, Point Tile, Item Source, string Name, string Area,
        NetMutex Mutex, Action Open, Func<bool> StillPresent, Chest? Chest = null, Object? AutoGrabber = null,
        Building? Building = null)
    {
        internal Building? Site => Building ?? Location.ParentBuilding;
        internal IEnumerable<Item> Contents => Chest != null ? Chest.GetItemsForPlayer() : ((StorageFurniture)Source).heldItems;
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
            if (e.OldMenu == listMenu)
                listMenu?.Blur();
            if (openedChest is not null && !IsBrowsing(e.NewMenu))
                Release();
            if (returnToBoard is not null && e.NewMenu != listMenu && !IsBrowsing(e.NewMenu))
            {
                Action resume = returnToBoard;
                returnToBoard = null;
                if (returning && e.NewMenu is null && CanBrowse)
                    resume();
            }
            if (e.NewMenu != listMenu && !IsBrowsing(e.NewMenu))
                listMenu = null;
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            chestIcon = null;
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
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameMenu), nameof(GameMenu.draw), new[] { typeof(SpriteBatch) }),
            prefix: new HarmonyMethod(typeof(ChestBrowser), nameof(PositionExitTab)));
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

    private static int FindExitTab(GameMenu menu) => menu.invisible || GameMenu.forcePreventClose
        ? -1 : menu.tabs.FindIndex(tab => tab.name == "exit");

    private static void PositionExitTab(GameMenu __instance)
    {
        if (!CanBrowse || Game1.activeClickableMenu != __instance)
            return;

        // Move the actual exit hitbox before vanilla draws it. Keep its position stable across tab changes.
        int index = FindExitTab(__instance);
        if (index <= 0)
            return;
        var exit = __instance.tabs[index];
        int slots = CompanionDrone.Hangar is null ? 1 : 2;
        int minX = __instance.tabs[index - 1].bounds.Right + slots * exit.bounds.Width;
        exit.bounds.X = Math.Max(exit.bounds.X, minX);
    }

    internal static Rectangle IconLeftOf(Rectangle exit) =>
        new(exit.Left - ExitGap - IconSize, exit.Center.Y - IconSize / 2, IconSize, IconSize);

    internal static void DrawIcon(SpriteBatch b, Rectangle box, bool hovered, float scale = 0.7f)
    {
        instance.chestIcon ??= ItemRegistry.Create("(BC)130");
        instance.chestIcon.drawInMenu(b, new Vector2(box.Center.X - 32, box.Center.Y - 32),
            hovered ? scale + 0.1f : scale, 1f, 1f, StackDrawType.Hide, Color.White, drawShadow: false);
    }

    private static Rectangle? GetButton(IClickableMenu menu)
    {
        if (menu is GameMenu gameMenu)
        {
            int index = FindExitTab(gameMenu);
            if (index <= 0)
                return null;
            Rectangle tab = gameMenu.tabs[index].bounds;
            tab.X -= tab.Width;
            return tab.Left >= gameMenu.tabs[index - 1].bounds.Right ? tab : null;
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

    private static bool ContainsButton(IClickableMenu menu, Rectangle box, Point cursor)
    {
        if (menu is GameMenu)
            box.Inflate(-8, 0);
        return box.Contains(cursor);
    }

    private static Rectangle DroneTab(Rectangle chestTab) => new(chestTab.X - chestTab.Width, chestTab.Y, chestTab.Width, chestTab.Height);

    private static void DrawButton(IClickableMenu __instance, SpriteBatch b)
    {
        if (!CanBrowse || Game1.activeClickableMenu != __instance || GetButton(__instance) is not Rectangle box)
            return;

        bool hovered = ContainsButton(__instance, box, Game1.getMousePosition(ui_scale: true));
        string label = instance.translation.Get(__instance is GameMenu ? "chest-browser.title" : "chest-browser.switch");
        if (Game1.options.gamepadControls && CanUseShortcut(__instance))
            label = instance.translation.Get("chest-browser.gamepad", new { label });
        if (__instance is GameMenu)
        {
            if (CompanionDrone.Hangar is not null)
            {
                Rectangle drone = DroneTab(box);
                bool focus = ContainsButton(__instance, drone, Game1.getMousePosition(ui_scale: true));
                b.Draw(Game1.mouseCursors, drone, new Rectangle(16, 368, 16, 16), Color.White);
                CompanionDrone.DrawSprite(b, drone.Center.ToVector2(), 0, focus ? 2.4f : 2f, Color.White, 1f);
                if (focus)
                {
                    IClickableMenu.drawHoverText(b, instance.translation.Get("drone.hint"), Game1.smallFont);
                    __instance.drawMouse(b, ignore_transparency: true);
                }
            }
            // The skills tab supplies the empty frame behind the farmer portrait.
            b.Draw(Game1.mouseCursors, box, new Rectangle(16, 368, 16, 16), Color.White);
            DrawIcon(b, box, hovered, 0.95f);
            if (hovered)
            {
                IClickableMenu.drawHoverText(b, label, Game1.smallFont);
                __instance.drawMouse(b, ignore_transparency: true);
            }
            return;
        }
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
        if (!CanBrowse || Game1.activeClickableMenu != __instance || GetButton(__instance) is not Rectangle box)
            return true;
        if (__instance is GameMenu && CompanionDrone.Hangar is Building hangar && ContainsButton(__instance, DroneTab(box), new Point(x, y)))
        {
            if (__instance.readyToClose())
            {
                Game1.exitActiveMenu();
                CompanionDrone.Open(hangar, false);
            }
            return false;
        }
        if (!ContainsButton(__instance, box, new Point(x, y)))
            return true;

        instance.OpenFrom(__instance);
        return false;
    }

    // Other pages can bind Y to their own actions.
    private static bool CanUseShortcut(IClickableMenu menu) => menu is not GameMenu game || game.currentTab == GameMenu.inventoryTab;

    private static bool PressGamePadButton(IClickableMenu __instance, Buttons __0)
    {
        if (__0 != Buttons.Y || !CanBrowse || Game1.activeClickableMenu != __instance
            || !CanUseShortcut(__instance) || GetButton(__instance) is null)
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

        if (menu is GameMenu gameMenu)
            listMenu = new ChestMenu(this, Array.Empty<DeliveryGoods>(), gameMenu.currentTab);
        Release();
        ShowList();
        Game1.playSound("bigSelect");
    }

    internal static void OpenForBoard(DeliveryGoods[] goods, Action resume)
    {
        if (!CanBrowse)
            return;
        instance.returnToBoard = resume;
        instance.listMenu = new ChestMenu(instance, goods);
        instance.ShowList();
    }

    private void ShowList(string? status = null)
    {
        listMenu ??= new ChestMenu(this, Array.Empty<DeliveryGoods>());
        Game1.activeClickableMenu = listMenu;
        listMenu.Refresh(FindChests(), status);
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
                        buildingChest, Building: placedBuilding));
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
        string name = FarmRestaurant.DrinkShopName(building) ?? TokenParser.ParseText(building.GetData()?.Name) ?? fallback;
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

    private void OpenChest(Entry entry)
    {
        if (!entry.IsPresent)
        {
            ShowList(translation.Get("chest-browser.missing"));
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
        ShowList(translation.Get("chest-browser.busy"));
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
            ShowList(translation.Get("chest-browser.missing"));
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
