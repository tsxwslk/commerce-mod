using System;
using System.Linq;
using StardewModdingAPI;
using StardewValley;

namespace CommerceMod;

internal sealed class CommerceBoard
{
    internal const string WorkbenchId = "tsxwslk.CommerceMod_BouquetWorkbench";
    internal const string BouquetId = "(O)tsxwslk.CommerceMod_SpringBouquet";
    internal const string PakChoiId = "(O)tsxwslk.CommerceMod_PakChoi";
    private const string Accepted = "accepted";
    private const string Completed = "completed";
    private sealed record Commission(string TextKey, string SaveKey, string QuestId,
        (string Id, int Count)[] Materials, Func<bool> RewardAvailable, Action? GrantReward = null);

    private static readonly Commission Bouquet = new("bouquet", "tsxwslk.CommerceMod/BouquetCommission",
        "tsxwslk.CommerceMod_BouquetCommission", new[] { ("(O)388", 20), ("(O)771", 10) },
        () => ItemRegistry.GetData("(BC)" + WorkbenchId) is not null && CraftingRecipe.craftingRecipes.ContainsKey(WorkbenchId),
        () => Game1.player.craftingRecipes.TryAdd(WorkbenchId, 0));

    private static readonly Commission Pierre = new("pierre", "tsxwslk.CommerceMod/PierreCommission",
        "tsxwslk.CommerceMod_PierreCommission", new[] { ("(O)24", 8), ("(O)188", 4) },
        () => ItemRegistry.GetData("(O)tsxwslk.CommerceMod_PakChoiSeeds") is not null && ItemRegistry.GetData(PakChoiId) is not null);
    private readonly ITranslationHelper translation;

    internal CommerceBoard(ITranslationHelper translation) => this.translation = translation;

    internal static void RegisterQueries() =>
        GameStateQuery.Register("tsxwslk.CommerceMod_PakChoiInStock", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId && Game1.season == Season.Spring
            && HasUnlockedPakChoi(Game1.getFarm()));

    internal static bool HasCompleted(Farm farm) => GetState(farm, Bouquet) == Completed;
    internal static bool HasUnlockedPakChoi(Farm farm) => GetState(farm, Pierre) == Completed;

    internal void Open(Action<Action> openGus, Action? back = null)
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        Action reopen = () => Open(openGus, back);
        Farm farm = Game1.getFarm();
        Game1.activeClickableMenu = new CommerceServicesMenu(translation.Get("services.commerce-board"),
            translation.Get("services.back"), back, new[]
            {
                new CommerceServicesMenu.Option(Text(Bouquet, "title"), () => OpenCommission(Bouquet, reopen), Completed: HasCompleted(farm)),
                new CommerceServicesMenu.Option(Text(Pierre, "title"), () => OpenCommission(Pierre, reopen), Completed: HasUnlockedPakChoi(farm)),
                new CommerceServicesMenu.Option(translation.Get("services.gus-board-entry"), () => openGus(reopen))
            });
        Game1.playSound("bigSelect");
    }

    private void OpenCommission(Commission commission, Action back)
    {
        Farm farm = Game1.getFarm();
        string description = Text(commission, "description", Details(commission));
        string? state = GetState(farm, commission);
        CommerceServicesMenu.Option[] options;
        if (state == Completed)
        {
            description += "^" + Text(commission, "completed");
            options = Array.Empty<CommerceServicesMenu.Option>();
        }
        else if (state == Accepted)
        {
            description += "^" + translation.Get("commission.held", new { materials = FormatMaterials(commission, showHeld: true) });
            options = new[] { new CommerceServicesMenu.Option(translation.Get("commission.deliver"), () => Deliver(commission, back)) };
        }
        else
        {
            options = new[] { new CommerceServicesMenu.Option(translation.Get("commission.accept"), () =>
            {
                if (MarketStock.IsCommerceFarmHost() && !farm.modData.ContainsKey(commission.SaveKey))
                {
                    farm.modData[commission.SaveKey] = Accepted;
                    SyncJournal(farm, commission);
                    OpenCommission(commission, back);
                }
            }) };
        }

        Game1.activeClickableMenu = new CommerceServicesMenu(Text(commission, "title"),
            translation.Get("services.back"), back, options, description);
    }

    private void Deliver(Commission commission, Action back)
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        Farm farm = Game1.getFarm();
        if (GetState(farm, commission) != Accepted)
            return;

        Farmer player = Game1.player;
        if (!commission.RewardAvailable())
        {
            Game1.showRedMessage(translation.Get("commission.unavailable"));
            return;
        }
        if (commission.Materials.Any(material => player.Items.CountId(material.Id) < material.Count))
        {
            Game1.showRedMessage(translation.Get("commission.missing"));
            return;
        }

        foreach (var material in commission.Materials)
            player.Items.ReduceId(material.Id, material.Count);
        commission.GrantReward?.Invoke();
        farm.modData[commission.SaveKey] = Completed;
        CommerceJournal.Complete(commission.QuestId);
        Game1.playSound("questcomplete");
        OpenCommission(commission, back);
    }

    internal void SyncJournal()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        Farm farm = Game1.getFarm();
        SyncJournal(farm, Bouquet);
        SyncJournal(farm, Pierre);
    }

    private void SyncJournal(Farm farm, Commission commission)
    {
        if (GetState(farm, commission) == Accepted)
        {
            string objective = Text(commission, "journal", Details(commission));
            CommerceJournal.Track(commission.QuestId, Text(commission, "title"), objective, objective);
        }
        else
            CommerceJournal.Remove(commission.QuestId);
    }

    private string Text(Commission commission, string key, object? tokens = null) =>
        translation.Get($"commission.{commission.TextKey}.{key}", tokens);

    private object Details(Commission commission) => new { materials = FormatMaterials(commission, showHeld: false) };

    private string FormatMaterials(Commission commission, bool showHeld) => string.Join(
        translation.Get("commission.material-separator"), commission.Materials.Select(material =>
        {
            string name = ItemRegistry.GetDataOrErrorItem(material.Id).DisplayName;
            return showHeld ? $"{name} {Game1.player.Items.CountId(material.Id)}/{material.Count}" : $"{name} ×{material.Count}";
        }));

    private static string? GetState(Farm farm, Commission commission) => farm.modData.GetValueOrDefault(commission.SaveKey);
}
