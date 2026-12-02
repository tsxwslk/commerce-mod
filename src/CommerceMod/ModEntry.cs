using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace CommerceMod;

public sealed class ModEntry : Mod
{
    private const string CommerceFarmId = "tsxwslk.CommerceMod_Farm";
    private const string StarterStallMailId = "tsxwslk.CommerceMod_StarterStall";

    public override void Entry(IModHelper helper)
    {
        helper.Events.GameLoop.DayStarted += DeliverStarterStall;
    }

    private void DeliverStarterStall(object? sender, DayStartedEventArgs e)
    {
        if (Context.IsMainPlayer
            && Game1.GetFarmTypeID() == CommerceFarmId
            && !Game1.player.hasOrWillReceiveMail(StarterStallMailId)
            && DataLoader.Mail(Game1.content).ContainsKey(StarterStallMailId))
        {
            Game1.player.mailbox.Add(StarterStallMailId);
        }
    }
}
