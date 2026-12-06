using System.Linq;
using StardewValley;
using StardewValley.Quests;

namespace CommerceMod;

internal static class CommerceJournal
{
    internal static void Track(string id, string title, string description, string objective)
    {
        Quest? quest = Find(id);
        if (quest is null)
        {
            quest = new Quest();
            quest.id.Value = id;
            quest.questType.Value = Quest.type_basic;
            quest.showNew.Value = true;
            quest.accept();
            Game1.player.questLog.Add(quest);
        }
        quest.questTitle = title;
        quest.questDescription = description;
        quest.currentObjective = objective;
    }

    internal static void Complete(string id) => Find(id)?.questComplete();

    internal static void Remove(string id)
    {
        if (Find(id) is Quest quest)
            Game1.player.questLog.Remove(quest);
    }

    private static Quest? Find(string id) => Game1.player.questLog.FirstOrDefault(quest => quest.id.Value == id);
}
