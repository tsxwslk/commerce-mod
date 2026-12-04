using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;

namespace CommerceMod;

internal sealed class GusDeliveryMenu : QuestContainerMenu
{
    private const int FridgeSlots = 36;
    private const int FridgeRows = 3;
    private readonly GusOrder.Order order;
    private readonly ITranslationHelper translation;
    private readonly Farmer player = Game1.player;
    private readonly string itemName;

    internal GusDeliveryMenu(GusOrder.Order order, ITranslationHelper translation)
        : base(new Item[FridgeSlots], rows: FridgeRows, highlight_method: item => item?.QualifiedItemId == order.ItemId)
    {
        this.order = order;
        this.translation = translation;
        itemName = ItemRegistry.GetDataOrErrorItem(order.ItemId).DisplayName;
        stackCapacityCheck = item => item.QualifiedItemId == order.ItemId ? GusOrder.Quantity - Deposited : 0;

        int columns = FridgeSlots / FridgeRows;
        for (int column = 0; column < columns; column++)
        {
            ClickableComponent fridgeSlot = ItemsToGrabMenu.inventory[FridgeSlots - columns + column];
            ClickableComponent backpackSlot = inventory.inventory[column];
            fridgeSlot.downNeighborID = backpackSlot.myID;
            backpackSlot.upNeighborID = fridgeSlot.myID;
        }
        Layout();
        if (Game1.options.SnappyMenus)
            snapCursorToCurrentSnappedComponent();
    }

    private int Deposited => ItemsToGrabMenu.actualInventory.Sum(item => item?.Stack ?? 0);

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.65f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        string label = translation.Get("gus-order.fridge-progress", new { item = itemName, count = Deposited, GusOrder.Quantity });
        SpriteText.drawStringHorizontallyCenteredAt(b, label, xPositionOnScreen + width / 2, yPositionOnScreen + 22);
        ItemsToGrabMenu.draw(b);
        inventory.draw(b);
        okButton.draw(b);
        string hover = ItemsToGrabMenu.descriptionTitle;
        if (string.IsNullOrEmpty(hover))
            hover = hoverText;
        if (!string.IsNullOrEmpty(hover))
            drawHoverText(b, hover, Game1.smallFont);
        drawMouse(b);
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Layout();

    private void Layout()
    {
        const int fridgeOffset = 68;
        int backpackOffset = fridgeOffset + ItemsToGrabMenu.height + 16;
        int confirmOffset = backpackOffset + inventory.height;
        width = inventory.width + 48;
        height = confirmOffset + okButton.bounds.Height + 22;
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        inventory.movePosition(xPositionOnScreen + 24 - inventory.xPositionOnScreen, yPositionOnScreen + backpackOffset - inventory.yPositionOnScreen);
        ItemsToGrabMenu.movePosition(xPositionOnScreen + (width - ItemsToGrabMenu.width) / 2 - ItemsToGrabMenu.xPositionOnScreen,
            yPositionOnScreen + fridgeOffset - ItemsToGrabMenu.yPositionOnScreen);
        okButton.bounds.X = xPositionOnScreen + width - 84;
        okButton.bounds.Y = yPositionOnScreen + confirmOffset;
        okButton.leftNeighborID = inventory.inventory[^1].myID;
    }

    protected override void cleanupBeforeExit()
    {
        int count = Deposited;
        if (count == GusOrder.Quantity && GusOrder.TryCompleteDelivery(order))
        {
            ClearDeposits();
            Game1.playSound("coin");
            Game1.showGlobalMessage(translation.Get("gus-order.delivery-paid", new { order.Reward }));
        }
        else if (count > 0)
        {
            ReturnItems();
            Game1.showGlobalMessage(translation.Get("gus-order.delivery-returned"));
        }
        base.cleanupBeforeExit();
    }

    public override void emergencyShutDown()
    {
        ReturnItems();
        base.emergencyShutDown();
    }

    internal void ReturnItems()
    {
        var deposits = ItemsToGrabMenu.actualInventory;
        for (int i = 0; i < deposits.Count; i++)
        {
            if (deposits[i] is not Item item)
                continue;

            deposits[i] = null!;
            Item? remainder = player.addItemToInventory(item);
            if (remainder is not null)
                Game1.createItemDebris(remainder, player.Position, player.FacingDirection, player.currentLocation);
        }
    }

    private void ClearDeposits()
    {
        var deposits = ItemsToGrabMenu.actualInventory;
        for (int i = 0; i < deposits.Count; i++)
            deposits[i] = null!;
    }
}
