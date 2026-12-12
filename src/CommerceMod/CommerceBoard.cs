using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;

namespace CommerceMod;

internal sealed class CommerceBoard
{
    internal const string WorkbenchId = "tsxwslk.CommerceMod_BouquetWorkbench";
    internal const string BouquetId = "(O)tsxwslk.CommerceMod_SpringBouquet";
    internal const string PakChoiId = "(O)tsxwslk.CommerceMod_PakChoi";
    internal const string QuailId = "tsxwslk.CommerceMod_Quail";
    internal const string QuailEggId = "(O)tsxwslk.CommerceMod_QuailEgg";
    private const string SeaBassId = "(O)tsxwslk.CommerceMod_SeaBass";
    private const string SeafoodRecipe = "tsxwslk.CommerceMod_SeaBassSeaweedSoup";
    internal const string MeatTastingRecipe = "tsxwslk.CommerceMod_MeatTastingPlatter";
    private const string MeatTastingPlatterId = "(O)tsxwslk.CommerceMod_MeatTastingPlatter";
    internal const string ChickenMeatId = "(O)tsxwslk.CommerceMod_ChickenMeat";
    internal const string BeefId = "(O)tsxwslk.CommerceMod_Beef";
    internal const string PorkId = "(O)tsxwslk.CommerceMod_Pork";
    private const string Accepted = "accepted";
    private const string Completed = "completed";
    private const string Expired = "expired";
    private const int ArknightsVisitDays = 2;
    private enum Tab { Available, Active, Completed, Contracts }
    private static readonly Tab[] Tabs = Enum.GetValues<Tab>();

    private sealed record Material(string Id, int Count, string[]? Alternatives = null, string? NameKey = null)
    {
        internal IEnumerable<string> AcceptedIds => Alternatives is null ? new[] { Id } : Alternatives.Prepend(Id);
        internal int Held(Farmer player) => AcceptedIds.Sum(id => player.Items.CountId(id));

        internal void TakeFrom(Farmer player)
        {
            int remaining = Count;
            foreach (string id in AcceptedIds)
            {
                int taken = Math.Min(remaining, player.Items.CountId(id));
                if (taken > 0)
                    player.Items.ReduceId(id, taken);
                remaining -= taken;
                if (remaining == 0)
                    break;
            }
        }
    }

    private sealed record Commission(string TextKey, string SaveKey, string QuestId,
        Material[] Materials, Func<bool> RewardAvailable, Action? GrantReward = null,
        int GoldReward = 0, string? PortraitAsset = null, bool Weekly = false, Func<Farm, bool>? Prerequisite = null,
        bool DeliverAtSaloon = false, Season? AvailableSeason = null, string? RecipeId = null, Action? OnAccept = null)
    {
        internal string LastDeliveryKey => SaveKey + "LastDeliveredDay";
        internal string DueDayKey => SaveKey + "DueDay";
    }

    private static readonly Commission Bouquet = new("bouquet", "tsxwslk.CommerceMod/BouquetCommission",
        "tsxwslk.CommerceMod_BouquetCommission", new Material[] { new("(O)388", 20), new("(O)771", 10) },
        () => ItemRegistry.GetData("(BC)" + WorkbenchId) is not null && CraftingRecipe.craftingRecipes.ContainsKey(WorkbenchId),
        () => Game1.player.craftingRecipes.TryAdd(WorkbenchId, 0));

    private static readonly Commission Pierre = new("pierre", "tsxwslk.CommerceMod/PierreCommission",
        "tsxwslk.CommerceMod_PierreCommission", new Material[] { new("(O)24", 8), new("(O)188", 4) },
        () => ItemRegistry.GetData("(O)tsxwslk.CommerceMod_PakChoiSeeds") is not null && ItemRegistry.GetData(PakChoiId) is not null);

    private static readonly Commission Marnie = new("marnie", "tsxwslk.CommerceMod/MarnieCommission",
        "tsxwslk.CommerceMod_MarnieCommission",
        new Material[] { new("(O)176", 8, new[] { "(O)180", "(O)174", "(O)182" }, "gus-order.chicken-eggs") },
        () => Game1.farmAnimalData.ContainsKey(QuailId) && ItemRegistry.GetData(QuailEggId) is not null,
        Prerequisite: farm => farm.buildings.Any(building => !building.isUnderConstruction()
            && building.GetIndoors() is AnimalHouse && building.GetData()?.ValidOccupantTypes?.Contains("Coop") == true));

    private static readonly Commission[] SeasonalTastings =
    {
        SeasonalTasting(Season.Spring, "(O)192", "(O)190"),
        SeasonalTasting(Season.Summer, "(O)256", "(O)260"),
        SeasonalTasting(Season.Fall, "(O)272", "(O)280"),
        SeasonalTasting(Season.Winter, "(O)412", "(O)416")
    };

    private static Commission SeasonalTasting(Season season, string firstVegetable, string secondVegetable)
    {
        string quest = $"{season}Tasting";
        string recipe = $"tsxwslk.CommerceMod_Roasted{season}Vegetables";
        return new Commission(season.ToString().ToLowerInvariant() + "-tasting", $"tsxwslk.CommerceMod/{quest}",
            $"tsxwslk.CommerceMod_{quest}", new Material[] { new(firstVegetable, 3), new(secondVegetable, 3), new("(O)247", 1) },
            () => ItemRegistry.GetData("(O)" + recipe) is not null && CraftingRecipe.cookingRecipes.ContainsKey(recipe),
            () => Game1.player.cookingRecipes.TryAdd(recipe, 0), DeliverAtSaloon: true, AvailableSeason: season, RecipeId: recipe);
    }

    private static readonly Commission SeafoodTasting = new("seafood-tasting", "tsxwslk.CommerceMod/SeafoodTasting",
        "tsxwslk.CommerceMod_SeafoodTasting",
        new Material[] { new(SeaBassId, 3), new("(O)152", 2) },
        () => ItemRegistry.GetData("(O)" + SeafoodRecipe) is not null && CraftingRecipe.cookingRecipes.ContainsKey(SeafoodRecipe),
        () => Game1.player.cookingRecipes.TryAdd(SeafoodRecipe, 0), DeliverAtSaloon: true);

    private static readonly Commission MeatTasting = new("meat-tasting", "tsxwslk.CommerceMod/MeatTasting",
        "tsxwslk.CommerceMod_MeatTasting", new Material[] { new(MeatTastingPlatterId, 1) },
        () => ItemRegistry.GetData("(O)" + MeatTastingRecipe) is not null && CraftingRecipe.cookingRecipes.ContainsKey(MeatTastingRecipe),
        GrantReward: () =>
        {
            Game1.getFarm().modData[MeatSupplyKey] = "1";
            Game1.player.cookingRecipes.Remove(MeatTastingRecipe);
            Game1.player.cookingRecipes.TryAdd("tsxwslk.CommerceMod_ChickenRoast", 0);
            Game1.player.cookingRecipes.TryAdd("tsxwslk.CommerceMod_BeefStew", 0);
            Game1.player.cookingRecipes.TryAdd("tsxwslk.CommerceMod_PorkChop", 0);
        }, DeliverAtSaloon: true, RecipeId: MeatTastingRecipe,
        OnAccept: () => Game1.player.cookingRecipes.TryAdd(MeatTastingRecipe, 0),
        Prerequisite: farm => FarmRestaurant.GetBuildings(farm).Any(building => !FarmRestaurant.IsBar(building)
            && FarmRestaurant.GetRoom(building) is not null) && MarketLedger.HasStableDiningTraffic(farm));

    private static readonly Commission[] ArknightsCommissions =
    {
        new("texas", "tsxwslk.CommerceMod/TexasCommission", "tsxwslk.CommerceMod_TexasCommission",
            new Material[] { new("(O)424", 2), new("(O)24", 2) }, () => true,
            GoldReward: 500, PortraitAsset: "Mods/tsxwslk.CommerceMod/TexasPortrait", Weekly: true),
        new("exusiai", "tsxwslk.CommerceMod/ExusiaiCommission", "tsxwslk.CommerceMod_ExusiaiCommission",
            new Material[] { new("(O)613", 3), new("(O)340", 2) }, () => true,
            GoldReward: 650, PortraitAsset: "Mods/tsxwslk.CommerceMod/ExusiaiPortrait", Weekly: true)
    };
    private static readonly Commission[] Commissions = new[] { Bouquet, Pierre, Marnie }.Concat(SeasonalTastings)
        .Append(SeafoodTasting).Append(MeatTasting).Concat(ArknightsCommissions).ToArray();

    private const string MeatSupplyKey = "tsxwslk.CommerceMod/MeatSupplyUnlocked";

    private readonly ITranslationHelper translation;
    private readonly IGameContentHelper content;
    private readonly MarketLedger ledger;
    private readonly ProcurementContracts contracts;

    internal CommerceBoard(ITranslationHelper translation, IGameContentHelper content, MarketLedger ledger, ProcurementContracts contracts)
    {
        this.translation = translation;
        this.content = content;
        this.ledger = ledger;
        this.contracts = contracts;
    }

    internal static void RegisterQueries()
    {
        GameStateQuery.Register("tsxwslk.CommerceMod_PakChoiInStock", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId && Game1.season == Season.Spring
            && HasUnlockedPakChoi(Game1.getFarm()));
        GameStateQuery.Register("tsxwslk.CommerceMod_QuailUnlocked", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId && GetState(Game1.getFarm(), Marnie) == Completed);
        GameStateQuery.Register("tsxwslk.CommerceMod_MeatTrialAvailable", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId
            && GetState(Game1.getFarm(), MeatTasting) == Accepted);
        GameStateQuery.Register("tsxwslk.CommerceMod_MeatSupplyUnlocked", (_, _) => Context.IsWorldReady
            && Game1.GetFarmTypeID() == ModEntry.CommerceFarmId
            && HasMeatSupply(Game1.getFarm()));
    }

    internal static bool HasCompleted(Farm farm) => GetState(farm, Bouquet) == Completed;
    internal static bool HasUnlockedPakChoi(Farm farm) => GetState(farm, Pierre) == Completed;
    internal static bool HasMeatSupply(Farm farm) => farm.modData.ContainsKey(MeatSupplyKey);
    internal static bool HasCompletedSeasonalTasting(Farm farm) =>
        SeasonalTastings.Any(commission => GetState(farm, commission) == Completed);

    internal static IEnumerable<string> GetLearnedSeasonalDishes() => SeasonalTastings
        .Where(commission => commission.RecipeId is string recipe && Game1.player.cookingRecipes.ContainsKey(recipe))
        .Select(commission => "(O)" + commission.RecipeId);

    internal bool HasTastingDelivery => PendingTastings().Any();

    private static IEnumerable<Commission> PendingTastings()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return Array.Empty<Commission>();
        Farm farm = Game1.getFarm();
        return Commissions.Where(commission => commission.DeliverAtSaloon && GetState(farm, commission) == Accepted);
    }

    internal IEnumerable<Response> GetTastingDeliveryChoices() => PendingTastings()
        .Select(commission => new Response(commission.QuestId, Text(commission, "title")));

    internal void OpenTastingDelivery(string questId)
    {
        if (Game1.currentLocation?.Name != "Saloon"
            || PendingTastings().FirstOrDefault(commission => commission.QuestId == questId) is not Commission tasting)
            return;

        string description = Text(tasting, "description", Details(tasting));
        if (GetDueDay(farm: Game1.getFarm(), tasting) is int due)
            description += "^" + Deadline(tasting, due);
        description += "^" + translation.Get("commission.held", new { materials = FormatMaterials(tasting, showHeld: true) });
        ShowDetail(Text(tasting, "title"), description,
            () => Game1.exitActiveMenu(),
            new CommerceServicesMenu.Option(translation.Get("commission.deliver"), () =>
            {
                if (!TryDeliver(tasting, _ => Game1.exitActiveMenu()))
                    return;

                Game1.exitActiveMenu();
                // This menu can replace the question dialogue opened by the fridge action.
                // Clear the dialogue/time pause state as well as the farmer input lock.
                Game1.dialogueUp = false;
                Game1.pauseTime = 0f;
                Game1.player.forceCanMove();
                Game1.showGlobalMessage(Text(tasting, "completed", Details(tasting)));
            }));
    }

    internal void DrawAvailableMarker(SpriteBatch batch)
    {
        if (Game1.eventUp || !MarketStock.IsCommerceFarmHost() || Game1.currentLocation is not Farm farm
            || !farm.TryGetMapPropertyAs("CommerceBoardRoof", out Point roof, false))
            return;

        Vector2 position = roof.ToVector2() * Game1.tileSize + new Vector2(Game1.tileSize / 2f, -20f);
        if (!Utility.isOnScreen(position, 24) || !HasAvailableOrder(farm))
            return;

        position.Y += 4f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250.0);
        batch.Draw(Game1.mouseCursors, Game1.GlobalToLocal(Game1.viewport, position), new Rectangle(395, 497, 3, 8),
            Color.White, 0f, new Vector2(1.5f, 4f), 4f, SpriteEffects.None, 1f);
    }

    private bool HasAvailableOrder(Farm farm) => Commissions.Any(commission => CanAccept(farm, commission))
        || GusOrder.GetOffer() is not null || contracts.HasAvailableOffer();

    internal void Open(Action? back = null) => OpenTab(Tab.Available, back);

    private void OpenTab(Tab tab, Action? back)
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        void OpenPage(Tab page) => OpenTab(page, back);
        var tabs = Tabs.Select(page => new CommerceServicesMenu.Option(translation.Get($"commerce-board.tab-{TabKey(page)}"),
            () => OpenPage(page))).ToArray();
        if (tab == Tab.Contracts)
        {
            contracts.Open(back, () => OpenPage(Tab.Contracts), tabs, (int)tab);
            return;
        }

        Farm farm = Game1.getFarm();
        var options = new List<CommerceServicesMenu.Option>();
        foreach (Commission commission in Commissions)
        {
            bool show = tab switch
            {
                Tab.Available => CanAccept(farm, commission),
                Tab.Active => GetState(farm, commission) == Accepted,
                _ => GetState(farm, commission) == Completed || GetLastDelivery(farm, commission) is not null
            };
            if (show)
                options.Add(new(Text(commission, "title"), () => OpenCommission(commission, tab, OpenPage),
                    Completed: tab == Tab.Completed));
        }

        GusOrder.Order? starter = GusOrder.GetStarterOrder();
        GusOrder.Offer? offer = tab == Tab.Available ? GusOrder.GetOffer() : null;
        GusOrder.Order? order = tab switch
        {
            Tab.Active => GusOrder.GetActiveOrder(),
            Tab.Completed when starter is { Delivered: true } => GusOrder.GetWeeklyOrders().LastReceipt ?? starter,
            _ => null
        };
        if (order is not null || offer is not null)
            options.Add(new(translation.Get("services.gus-board-entry"), () => OpenGus(tab, OpenPage), Completed: tab == Tab.Completed));

        string? description = options.Count == 0 ? translation.Get($"commerce-board.empty-{TabKey(tab)}").ToString() : null;
        if (tab == Tab.Available)
        {
            foreach (Commission commission in ArknightsCommissions)
            {
                if (GetState(farm, commission) != Expired || CanAccept(farm, commission)
                    || GetNextOfferDay(farm, commission) is not int next)
                    continue;

                string status = translation.Get("commission.visit-expired", new
                {
                    title = Text(commission, "title"),
                    date = FormatDate(next)
                });
                description = description is null ? status : description + "^" + status;
            }

            string? gusStatus = starter is { Delivered: true } && offer is null && GusOrder.GetActiveOrder() is null
                ? translation.Get("gus-order.weekly-wait", new { date = FormatDate(GusOrder.GetNextWeeklyDay(starter)) }).ToString()
                : !GusOrder.HasInvitation() && offer is null ? translation.Get("gus-order.locked").ToString() : null;
            if (gusStatus is not null)
                description = description is null ? gusStatus : description + "^" + gusStatus;

            if (GetState(farm, MeatTasting) is null && !CanAccept(farm, MeatTasting))
            {
                string meatStatus = translation.Get("commission.meat-tasting.locked");
                description = description is null ? meatStatus : description + "^" + meatStatus;
            }
        }

        Game1.activeClickableMenu = new CommerceServicesMenu(translation.Get("services.commerce-board"),
            translation.Get("services.back"), back, options.ToArray(), description, tabs: tabs, selectedTab: (int)tab);
        Game1.playSound("bigSelect");
    }

    private static string TabKey(Tab tab) => tab switch
    {
        Tab.Available => "available",
        Tab.Active => "active",
        Tab.Contracts => "contracts",
        _ => "completed"
    };

    private void OpenGus(Tab tab, Action<Tab> openPage)
    {
        Action back = () => openPage(tab);
        GusOrder.Order? starter = GusOrder.GetStarterOrder();
        string title = translation.Get(starter is { Delivered: true } ? "gus-order.weekly-title" : "services.gus-board-entry");
        if (tab == Tab.Completed && starter is { Delivered: true })
        {
            GusOrder.Order receipt = GusOrder.GetWeeklyOrders().LastReceipt ?? starter;
            string description = translation.Get("gus-order.receipt", new
            {
                item = GusOrder.GetItemName(receipt.ItemId), receipt.Quantity, receipt.Reward
            });
            if (receipt.DeliveredDay is int delivered)
                description += "^" + translation.Get("commerce-board.last-delivery", new { date = FormatDate(delivered) });
            ShowDetail(title, description, back);
        }
        else if (tab == Tab.Active && GusOrder.GetActiveOrder() is GusOrder.Order order)
        {
            ShowDetail(title, translation.Get("gus-order.active", new
            {
                item = GusOrder.GetItemName(order.ItemId), order.Quantity, order.Reward, due = FormatDate(order.DueDay),
                held = Game1.player.Items.Where(order.Accepts).Sum(item => item.Stack)
            }), back);
        }
        else if (tab == Tab.Available && GusOrder.GetOffer() is GusOrder.Offer offer)
        {
            string description = translation.Get(offer.WeekStartDay is null ? "gus-order.offer" : "gus-order.weekly-offer", new
            {
                item = GusOrder.GetItemName(offer.ItemId), offer.Quantity, offer.Reward, due = FormatDate(offer.DueDay)
            });
            var previous = starter is { Delivered: true } ? GusOrder.GetWeeklyOrders().Current : starter;
            if (previous is { IsExpired: true })
                description = translation.Get("gus-order.expired") + "^" + description;
            ShowDetail(title, description, back, new CommerceServicesMenu.Option(translation.Get("services.order-accept"), () =>
            {
                if (GusOrder.TryAccept(offer))
                {
                    Game1.showGlobalMessage(translation.Get("gus-order.accepted"));
                    OpenGus(Tab.Active, openPage);
                }
                else
                    back();
            }));
        }
        else
            back();
    }

    private void ShowDetail(string title, string description, Action back, params CommerceServicesMenu.Option[] options) =>
        Game1.activeClickableMenu = new CommerceServicesMenu(title, translation.Get("services.back"), back, options, description);

    internal static string FormatDate(int day)
    {
        var date = new WorldDate { TotalDays = day };
        return Utility.getDateStringFor(date.DayOfMonth, date.SeasonIndex, date.Year);
    }

    private void OpenCommission(Commission commission, Tab tab, Action<Tab> openPage)
    {
        Action back = () => openPage(tab);
        Farm farm = Game1.getFarm();
        string description = Text(commission, "description", Details(commission));
        CommerceServicesMenu.Option[] options;
        if (tab == Tab.Completed)
        {
            description += "^" + Text(commission, "completed", Details(commission));
            if (GetLastDelivery(farm, commission) is int day)
            {
                description += "^" + translation.Get("commerce-board.last-delivery", new { date = FormatDate(day) });
                if (GetNextOfferDay(farm, commission) is int next && Game1.Date.TotalDays < next)
                    description += "^" + translation.Get("commerce-board.next-commission", new { date = FormatDate(next) });
            }
            options = Array.Empty<CommerceServicesMenu.Option>();
        }
        else if (tab == Tab.Active && GetState(farm, commission) == Accepted)
        {
            if (GetDueDay(farm, commission) is int due)
                description += "^" + Deadline(commission, due);
            description += "^" + translation.Get("commission.held", new { materials = FormatMaterials(commission, showHeld: true) });
            options = commission.DeliverAtSaloon ? Array.Empty<CommerceServicesMenu.Option>()
                : new[] { new CommerceServicesMenu.Option(translation.Get("commission.deliver"), () =>
                {
                    if (TryDeliver(commission, openPage))
                        OpenCommission(commission, Tab.Completed, openPage);
                }) };
        }
        else if (tab == Tab.Available && CanAccept(farm, commission))
        {
            if (commission.Weekly)
                description += "^" + translation.Get("commission.visit-duration");
            if (commission.AvailableSeason is not null)
                description += "^" + Deadline(commission, GetSeasonEnd());
            options = new[] { new CommerceServicesMenu.Option(translation.Get("commission.accept"), () =>
            {
                if (MarketStock.IsCommerceFarmHost() && CanAccept(farm, commission))
                {
                    farm.modData[commission.SaveKey] = Accepted;
                    if (commission.Weekly || commission.AvailableSeason is not null)
                        RecordDueDay(farm, commission);
                    commission.OnAccept?.Invoke();
                    SyncJournal(farm, commission);
                    OpenCommission(commission, Tab.Active, openPage);
                }
            }) };
        }
        else
        {
            back();
            return;
        }

        Texture2D? portrait = commission.PortraitAsset is string asset && content.DoesAssetExist<Texture2D>(content.ParseAssetName(asset))
            ? content.Load<Texture2D>(asset) : null;
        Game1.activeClickableMenu = new CommerceServicesMenu(Text(commission, "title"),
            translation.Get("services.back"), back, options, description, portrait);
    }

    private bool TryDeliver(Commission commission, Action<Tab> openPage)
    {
        if (!MarketStock.IsCommerceFarmHost() || (commission.DeliverAtSaloon && Game1.currentLocation?.Name != "Saloon"))
            return false;
        Farm farm = Game1.getFarm();
        if (GetState(farm, commission) == Expired)
        {
            SyncJournal(farm, commission);
            Game1.showRedMessage(translation.Get(commission.AvailableSeason is null ? "commission.visit-ended" : "commission.season-ended"));
            openPage(Tab.Active);
            return false;
        }
        if (GetState(farm, commission) != Accepted)
            return false;

        Farmer player = Game1.player;
        if (!commission.RewardAvailable())
        {
            Game1.showRedMessage(translation.Get("commission.unavailable"));
            return false;
        }
        if (commission.Prerequisite?.Invoke(farm) == false)
        {
            Game1.showRedMessage(Text(commission, "prerequisite"));
            return false;
        }
        if (commission.Materials.Any(material => material.Held(player) < material.Count))
        {
            Game1.showRedMessage(translation.Get("commission.missing"));
            return false;
        }

        foreach (var material in commission.Materials)
            material.TakeFrom(player);
        commission.GrantReward?.Invoke();
        farm.modData[commission.SaveKey] = Completed;
        if (commission.GoldReward > 0)
        {
            player.Money = (int)Math.Min(int.MaxValue, (long)player.Money + commission.GoldReward);
            ledger.RecordOrderDelivery(farm, new MarketLedger.OrderDelivery("", 0, commission.GoldReward,
                $"commission.{commission.TextKey}.title"));
        }
        if (commission.Weekly)
            RecordLastDelivery(farm, commission);
        farm.modData.Remove(commission.DueDayKey);
        CommerceJournal.Complete(commission.QuestId);
        Game1.playSound("questcomplete");
        return true;
    }

    internal void SyncJournal()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;
        Farm farm = Game1.getFarm();
        foreach (Commission commission in Commissions)
        {
            // Ensure older saves with an accepted tasting can cook its trial dish after updating.
            if (ReferenceEquals(commission, MeatTasting) && GetState(farm, commission) == Accepted)
                Game1.player.cookingRecipes.TryAdd(MeatTastingRecipe, 0);
            // The old one-time orders saved completion without a delivery date.
            if (commission.Weekly && GetState(farm, commission) == Completed && GetLastDelivery(farm, commission) is null)
                RecordLastDelivery(farm, commission);
            // Before seasonal deadlines, the summer tasting could be accepted in any season.
            if (commission.AvailableSeason is Season season && farm.modData.GetValueOrDefault(commission.SaveKey) == Accepted
                && GetDueDay(farm, commission) is null)
            {
                if (Game1.season == season)
                    RecordDueDay(farm, commission);
                else
                    farm.modData[commission.SaveKey] = Expired;
            }
            // Previously accepted Arknights commissions had no timer.
            if (commission.Weekly && GetState(farm, commission) == Accepted && GetDueDay(farm, commission) is null)
                RecordDueDay(farm, commission);
            SyncJournal(farm, commission);
        }
    }

    private void SyncJournal(Farm farm, Commission commission)
    {
        if (GetState(farm, commission) == Accepted)
        {
            string objective = Text(commission, "journal", Details(commission));
            if (GetDueDay(farm, commission) is int due)
                objective += " " + Deadline(commission, due);
            CommerceJournal.Track(commission.QuestId, Text(commission, "title"), objective, objective);
        }
        else
            CommerceJournal.Remove(commission.QuestId);
    }

    private string Text(Commission commission, string key, object? tokens = null)
    {
        string group = commission.AvailableSeason is not null && key != "title" ? "seasonal-tasting" : commission.TextKey;
        return translation.Get($"commission.{group}.{key}", tokens);
    }

    private string Deadline(Commission commission, int due) => translation.Get(
        commission.AvailableSeason is null ? "commission.visit-deadline" : "commission.season-deadline", new { date = FormatDate(due) });

    private object Details(Commission commission) => new
    {
        materials = FormatMaterials(commission, showHeld: false),
        reward = commission.GoldReward,
        dish = commission.RecipeId is string recipe ? ItemRegistry.GetDataOrErrorItem("(O)" + recipe).DisplayName : ""
    };

    private string FormatMaterials(Commission commission, bool showHeld) => string.Join(
        translation.Get("commission.material-separator"), commission.Materials.Select(material =>
        {
            string name = material.NameKey is string key ? translation.Get(key) : ItemRegistry.GetDataOrErrorItem(material.Id).DisplayName;
            return showHeld ? $"{name} {material.Held(Game1.player)}/{material.Count}" : $"{name} ×{material.Count}";
        }));

    private static string? GetState(Farm farm, Commission commission)
    {
        string? state = farm.modData.GetValueOrDefault(commission.SaveKey);
        if (state == Accepted && ((commission.AvailableSeason is Season season && Game1.season != season)
            || (GetDueDay(farm, commission) is int due && Game1.Date.TotalDays > due)))
            return Expired;
        return state;
    }

    private static bool CanAccept(Farm farm, Commission commission)
    {
        string? state = GetState(farm, commission);
        if (commission.AvailableSeason is Season season)
            return Game1.season == season && state is (null or Expired);

        return state switch
        {
            null => commission.Prerequisite?.Invoke(farm) != false,
            Completed or Expired => GetNextOfferDay(farm, commission) is int day && Game1.Date.TotalDays >= day,
            _ => false
        };
    }

    private static int? GetNextOfferDay(Farm farm, Commission commission)
    {
        int? lastDay = GetState(farm, commission) switch
        {
            Completed when commission.Weekly => GetLastDelivery(farm, commission),
            Expired => GetDueDay(farm, commission),
            _ => null
        };
        return lastDay is int day ? GusOrder.GetNextWeekStart(day) : null;
    }

    private static int? GetDueDay(Farm farm, Commission commission) => ReadDay(farm, commission.DueDayKey);
    private static int? GetLastDelivery(Farm farm, Commission commission) => ReadDay(farm, commission.LastDeliveryKey);

    private static int? ReadDay(Farm farm, string key) =>
        int.TryParse(farm.modData.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out int day) ? day : null;

    private static int GetSeasonEnd() => Game1.Date.TotalDays + WorldDate.DaysPerMonth - Game1.dayOfMonth;

    private static void RecordDueDay(Farm farm, Commission commission)
    {
        int due = commission.AvailableSeason is null ? Game1.Date.TotalDays + ArknightsVisitDays - 1 : GetSeasonEnd();
        farm.modData[commission.DueDayKey] = due.ToString(CultureInfo.InvariantCulture);
    }

    private static void RecordLastDelivery(Farm farm, Commission commission) =>
        farm.modData[commission.LastDeliveryKey] = Game1.Date.TotalDays.ToString(CultureInfo.InvariantCulture);
}
