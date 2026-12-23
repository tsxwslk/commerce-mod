using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using StardewValley.Pathfinding;
using StardewValley.TerrainFeatures;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class MarketRetail
{
    private const string OpenKey = "tsxwslk.CommerceMod/StallOpen";
    private const int MinutesBetweenArrivals = 10;
    private const int EntranceRadius = 2 * Game1.tileSize;

    private static readonly Point[] Steps = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
    private readonly ITranslationHelper translation;
    private readonly Dictionary<NPC, Visit> visits = new();
    private int lastCheckTime = -1;

    internal MarketLedger Ledger { get; }

    private enum VisitStage { ToShop, ToCounter, ToShopExit, ToFarmExit }

    private sealed record Visit(Farm Farm, NPC Buyer, GameLocation Origin, Vector2 OriginPosition, int OriginFacing, int OriginSpeed,
        float OriginAddedSpeed, bool OriginIgnoredSchedule, int DepartureTime, int ScheduleTime,
        Point FarmEntrance, Point ReturnTile, int Deadline, GameLocation Location, Point Destination, VisitStage Stage,
        PathFindController? Movement, Building? Shop, Offer? Offer, HashSet<Building> AttemptedShops,
        HashSet<Furniture> SkippedCounters, MarketShopping Shopping);

    private sealed record ShopRoute(Building Shop, Point Door, Stack<Point> Path);
    private sealed record Offer(Furniture Table, Object Item, MarketShopping.Purchase Purchase, int Price,
        (int Match, int Priority, int MissingQuantity) Rank);
    private sealed record CounterRoute(Offer Offer, Point Counter, Stack<Point> Path);

    internal MarketRetail(IModHelper helper)
    {
        translation = helper.Translation;
        Ledger = new MarketLedger(translation);
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) => Update();
        helper.Events.GameLoop.DayStarted += (_, _) => lastCheckTime = -1;
        helper.Events.GameLoop.DayEnding += (_, _) => FinishAllVisits();
        helper.Events.GameLoop.Saving += (_, _) => FinishAllVisits();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => visits.Clear();
    }

    // Real villagers use path controllers. Keep their outdoor walks serialized, but
    // reserve only the shared doorway for the separately animated dining guests.
    private bool UsingFarmApproach => visits.Values.Any(visit => visit.Location == visit.Farm);
    internal bool AtFarmEntrance => visits.Values.Any(visit => visit.Location == visit.Farm
        && NearEntrance(visit.Buyer.Position, visit.FarmEntrance));

    internal static bool NearEntrance(Vector2 position, Point entrance) =>
        Vector2.DistanceSquared(position, entrance.ToVector2() * Game1.tileSize) <= EntranceRadius * EntranceRadius;

    internal static bool IsOpen(Furniture table) => table.IsTable() &&
        (table.modData.TryGetValue(OpenKey, out string? value) ? value == "1" : MarketStock.IsMarketFurniture(table));

    internal Furniture? GetFacingTable()
    {
        if (!MarketStock.IsCommerceFarmHost() || Game1.currentLocation is not Farm farm)
            return null;

        Vector2 tile = Utility.getTranslatedVector2(Game1.player.Tile, Game1.player.FacingDirection, 1f);
        return farm.GetFurnitureAt(tile) is Furniture table && table.IsTable() ? table : null;
    }

    internal void Toggle(Furniture table)
    {
        if (GetFacingTable() != table)
            return;

        bool open = !IsOpen(table);
        table.modData[OpenKey] = open ? "1" : "0";
        Game1.showGlobalMessage(translation.Get(open ? "market-retail.opened" : "market-retail.closed"));
    }

    private void Update()
    {
        if (!MarketStock.IsCommerceFarmHost())
            return;

        foreach (Visit active in visits.Values.ToArray())
            UpdateVisit(active);

        if (Game1.timeOfDay < RetailVillagers.FirstArrival || Game1.timeOfDay > RetailVillagers.LastArrival || lastCheckTime == Game1.timeOfDay
            || Game1.eventUp || !Game1.shouldTimePass())
            return;

        if (UsingFarmApproach || RestaurantGuests.AtFarmEntrance || !RetailVillagers.IsRetailDay)
            return;

        lastCheckTime = Game1.timeOfDay;
        Farm farm = Game1.getFarm();
        MarketLedger.Day day = Ledger.GetToday(farm);
        int now = Utility.ConvertTimeToMinutes(Game1.timeOfDay);
        if (day.LastArrivalMinute is int lastArrival && now >= lastArrival && now - lastArrival < MinutesBetweenArrivals)
            return;

        TryStartVisit(farm, now, day);
    }

    private void TryStartVisit(Farm farm, int now, MarketLedger.Day day)
    {
        if (!farm.TryGetMapPropertyAs("BusStopEntry", out Point entrance, false))
            return;

        bool entranceOpen = IsWalkable(farm, entrance);
        var occupied = visits.Values.Select(visit => visit.Shop).OfType<Building>().ToHashSet();
        bool openStand = HasStockedCounter(farm);
        if (!openStand && !FarmShop.GetBuildings(farm).Any(building => !building.isMoving && !occupied.Contains(building)
            && FarmShop.GetInterior(building) is GameLocation shop && FarmShop.IsOpen(shop) && HasStockedCounter(shop)))
            return;

        var visited = day.Visitors.ToHashSet(StringComparer.Ordinal);
        foreach (var candidate in Ledger.GetRetailRotation(farm).Where(npc => !visited.Contains(npc.Name))
            .Select(npc => (Buyer: npc, Deadline: RetailVillagers.GetDeadline(npc, farm, Game1.timeOfDay)))
            .Where(candidate => candidate.Deadline.HasValue))
        {
            NPC buyer = candidate.Buyer;
            GameLocation origin = buyer.currentLocation;
            if (origin != farm && !entranceOpen)
                continue;
            Point start = origin == farm ? buyer.TilePoint : entrance;
            var attempted = new HashSet<Building>();
            var shopping = new MarketShopping(buyer, Ledger.GetFollowUps(farm, buyer.Name));
            // Leave time to reach the counter and come back before the next vanilla departure.
            int deadline = candidate.Deadline.GetValueOrDefault();
            int walkingBudget = deadline - now - 20;
            ShopRoute? shopRoute = FindShopRoute(farm, start, occupied, shopping, walkingBudget);
            CounterRoute? stall = shopRoute is null && openStand ? FindCounter(farm, start, shopping) : null;
            Stack<Point>? route = shopRoute?.Path ?? stall?.Path;
            if (route is null || route.Count > walkingBudget)
                continue;
            if (shopRoute is not null)
                attempted.Add(shopRoute.Shop);

            Vector2 startPosition = buyer.Position;
            int startFacing = buyer.FacingDirection;
            int speed = buyer.speed;
            float addedSpeed = buyer.addedSpeed;
            int scheduleTime = buyer.lastAttemptedSchedule;
            bool ignoredSchedule = buyer.ignoreScheduleToday;
            buyer.ignoreScheduleToday = true;
            if (origin != farm)
                WarpBuyer(buyer, farm, start);
            Point destination = shopRoute?.Door ?? stall!.Counter;
            var arrival = new Visit(farm, buyer, origin, startPosition, startFacing, speed, addedSpeed,
                ignoredSchedule, Game1.timeOfDay, scheduleTime, entrance, start, deadline, farm, destination,
                shopRoute is null ? VisitStage.ToCounter : VisitStage.ToShop, null, shopRoute?.Shop, stall?.Offer, attempted, new(), shopping);
            Move(arrival, farm, route, destination, arrival.Stage, stall?.Offer);
            Ledger.RecordArrival(farm, buyer.Name, now, shopping);
            return;
        }
    }

    private static bool HasStockedCounter(GameLocation location) => location.furniture.Any(table => table.IsTable()
        && (location is not Farm || IsOpen(table)) && MarketStock.CanSell(table.heldObject.Value));

    private void UpdateVisit(Visit active)
    {
        if (active.Buyer.currentLocation != active.Location || active.Movement?.pausedTimer >= 5000
            || Utility.ConvertTimeToMinutes(Game1.timeOfDay) >= active.Deadline)
        {
            FinishVisit(active, resumeSchedule: true);
            return;
        }

        if ((active.Movement is not null && active.Buyer.controller == active.Movement) || Game1.eventUp || !Game1.shouldTimePass())
            return;

        if (active.Movement?.pathToEndPoint.Count > 0 || active.Buyer.TilePoint != active.Destination)
        {
            FinishVisit(active, resumeSchedule: true);
            return;
        }

        switch (active.Stage)
        {
            case VisitStage.ToShop:
                EnterShop(active);
                break;
            case VisitStage.ToCounter:
                if (!SellAtCounter(active) && active.Offer is Offer unavailable)
                    active.SkippedCounters.Add(unavailable.Table);
                if (active.Shopping.HasRemaining && HasTimeToShop(active)
                    && (active.Shop is null || IsShopOpen(active))
                    && FindCounter(active.Location, active.Destination, active.Shopping, active.SkippedCounters, allowFallback: false) is CounterRoute nearby)
                {
                    Move(active, active.Location, nearby.Path, nearby.Counter, VisitStage.ToCounter, nearby.Offer);
                }
                else if (active.Shop is null)
                    WalkToExit(active, active.Farm, active.ReturnTile, VisitStage.ToFarmExit);
                else if (FarmShop.GetInsideDoor(active.Location) is Point insideDoor)
                    WalkToExit(active, active.Location, insideDoor, VisitStage.ToShopExit);
                else
                    FinishVisit(active, resumeSchedule: true);
                break;
            case VisitStage.ToShopExit:
                if (active.Shop is not Building shop || !active.Farm.buildings.Contains(shop))
                {
                    FinishVisit(active, resumeSchedule: true);
                    break;
                }
                Point outsideDoor = FarmShop.GetOutsideDoor(shop);
                if (!IsWalkable(active.Farm, outsideDoor))
                {
                    FinishVisit(active, resumeSchedule: true);
                    break;
                }
                WarpBuyer(active.Buyer, active.Farm, outsideDoor);
                ContinueShopping(active with { Location = active.Farm, Shop = null });
                break;
            case VisitStage.ToFarmExit:
                FinishVisit(active, resumeSchedule: true);
                break;
        }
    }

    private void EnterShop(Visit active)
    {
        if (active.Shop is Building building && !building.isMoving && active.Farm.buildings.Contains(building)
            && FarmShop.GetInterior(building) is GameLocation shop && FarmShop.IsOpen(shop)
            && active.Destination == FarmShop.GetOutsideDoor(building)
            && FarmShop.GetInsideDoor(shop) is Point insideDoor && IsWalkable(shop, insideDoor))
        {
            if (FindShopEntryCounter(shop, insideDoor, active.Shopping) is CounterRoute counter)
            {
                WarpBuyer(active.Buyer, shop, insideDoor);
                active.Buyer.faceDirection(0);
                Move(active, shop, counter.Path, counter.Counter, VisitStage.ToCounter, counter.Offer);
                return;
            }
        }
        ContinueShopping(active);
    }

    private void ContinueShopping(Visit active)
    {
        int minutesRemaining = active.Deadline - Utility.ConvertTimeToMinutes(Game1.timeOfDay);
        if (active.Shopping.HasRemaining && minutesRemaining >= 30
            && FindShopRoute(active.Farm, active.Buyer.TilePoint, active.AttemptedShops.Concat(visits.Values
                .Where(other => other.Buyer != active.Buyer).Select(other => other.Shop).OfType<Building>()).ToHashSet(),
                active.Shopping, minutesRemaining - 20) is ShopRoute next)
        {
            active.AttemptedShops.Add(next.Shop);
            Move(active with { Shop = next.Shop }, active.Farm, next.Path, next.Door, VisitStage.ToShop);
            return;
        }
        WalkToExit(active, active.Farm, active.ReturnTile, VisitStage.ToFarmExit);
    }

    private static bool HasTimeToShop(Visit active) => active.Deadline - Utility.ConvertTimeToMinutes(Game1.timeOfDay) >= 30;

    private static bool IsShopOpen(Visit active) => active.Shop is Building shop && !shop.isMoving
        && active.Farm.buildings.Contains(shop) && FarmShop.GetInterior(shop) == active.Location && FarmShop.IsOpen(active.Location);

    private static ShopRoute? FindShopRoute(Farm farm, Point start, HashSet<Building> attempted, MarketShopping shopping,
        int maxWalk)
    {
        var shops = new List<(Building Building, Point Door, (int FollowUp, int Bouquet, int Covered, int Exact, int Match, int Priority, int MissingQuantity) Rank)>();
        bool wantsBouquet = shopping.Wishes.Any(w => w.Category == GardenMarket.BouquetCategory && shopping.GetRemaining(w) > 0);
        foreach (Building building in FarmShop.GetBuildings(farm))
        {
            if (attempted.Contains(building) || building.isMoving || FarmShop.GetInterior(building) is not GameLocation shop
                || !FarmShop.IsOpen(shop) || FarmShop.GetInsideDoor(shop) is not Point insideDoor || !IsWalkable(shop, insideDoor))
                continue;

            var reachable = GetOffers(shop, shopping, skipped: null, allowFallback: true)
                .Where(offer => FindRoute(shop, insideDoor, CounterTiles(offer.Table), out _) is not null)
                .OrderBy(offer => offer.Rank).ToArray();
            if (reachable.Length == 0)
                continue;

            var wishOffers = reachable.Where(offer => offer.Purchase.Wish is not null).GroupBy(offer => offer.Purchase.Wish!);
            int covered = wishOffers.Count(group => CanFillWish(shop, group, group.First().Purchase.Quantity));
            int exact = wishOffers.Count(group => CanFillWish(shop, group.Where(offer => offer.Purchase.Exact), group.First().Purchase.Quantity));
            bool hasFollowUp = reachable.Any(offer => offer.Purchase is { Exact: true, Wish.FollowUp: true });
            int bouquet = wantsBouquet ? reachable.Where(offer => offer.Purchase.Wish?.Category == GardenMarket.BouquetCategory)
                .Select(offer => offer.Rank.Match).DefaultIfEmpty(3).Min() : 0;
            var best = reachable[0].Rank;
            shops.Add((building, FarmShop.GetOutsideDoor(building), (hasFollowUp ? 0 : 1, bouquet, -covered, -exact, best.Match, best.Priority, best.MissingQuantity)));
        }
        foreach (var ranked in shops.GroupBy(shop => shop.Rank).OrderBy(group => group.Key))
        {
            if (FindRoute(farm, start, ranked.Select(shop => shop.Door), out Point door) is not Stack<Point> route || route.Count > maxWalk)
                continue;

            // Keep the chosen shop and its original route when the space in front is blocked.
            Point approach = door + new Point(0, 1);
            if (route.Count > 0 && start != approach && !route.Contains(approach)
                && FindRoute(farm, start, new[] { approach }, out _) is Stack<Point> fromFront
                && fromFront.Count < maxWalk && !fromFront.Contains(door))
            {
                route = new Stack<Point>(fromFront.Append(door).Reverse());
            }
            return new ShopRoute(ranked.First(shop => shop.Door == door).Building, door, route);
        }
        return null;
    }

    private static bool CanFillWish(GameLocation shop, IEnumerable<Offer> offers, int quantity)
    {
        Offer[] counters = offers.ToArray();
        if (counters.Length >= quantity)
            return true;

        // Several displays can share a chest. Count each matching inventory stack once.
        long stock = counters.SelectMany(offer => MarketStock.GetMatchingStock(shop, offer.Table, offer.Item, offer.Price))
            .Distinct<Object>(ReferenceEqualityComparer.Instance).Sum(item => (long)item.Stack);
        return counters.Length + stock >= quantity;
    }

    private void WalkToExit(Visit active, GameLocation location, Point exit, VisitStage stage)
    {
        Stack<Point>? route = FindRoute(location, active.Buyer.TilePoint, new[] { exit }, out _);
        if (route is null)
        {
            FinishVisit(active, resumeSchedule: true);
            return;
        }

        Move(active, location, route, exit, stage);
    }

    private void Move(Visit active, GameLocation location, Stack<Point> route, Point destination, VisitStage stage, Offer? offer = null)
    {
        int facing = stage switch
        {
            VisitStage.ToShop => 0,
            VisitStage.ToCounter when offer is not null => FaceTable(destination, offer.Table),
            _ => 1
        };
        PathFindController? movement = route.Count > 0 ? CreateMovement(route, active.Buyer, location, facing) : null;
        visits[active.Buyer] = active with { Location = location, Destination = destination, Stage = stage, Movement = movement, Offer = offer };
        active.Buyer.controller = movement;
        active.Buyer.speed = 4;
        active.Buyer.addedSpeed = 0;
        if (movement is null)
            active.Buyer.faceDirection(facing);
    }

    private static void WarpBuyer(NPC buyer, GameLocation location, Point destination)
    {
        Game1.warpCharacter(buyer, location, destination.ToVector2());
        buyer.setTileLocation(destination.ToVector2());
    }

    private static PathFindController CreateMovement(Stack<Point> path, NPC buyer, GameLocation location, int facing)
    {
        // A zero endpoint keeps the game from skipping the walk when nobody is present.
        return new PathFindController(path, location, buyer, Point.Zero)
        {
            finalFacingDirection = facing,
            nonDestructivePathing = true
        };
    }

    private bool SellAtCounter(Visit active)
    {
        if (active.Offer is not Offer offer)
            return false;
        Furniture table = offer.Table;
        bool open = active.Shop is null ? IsOpen(table) : IsShopOpen(active);
        if (!open)
            return false;

        Object item = offer.Item;
        if (!active.Location.furniture.Contains(table) || !CounterTiles(table).Contains(active.Destination)
            || !ReferenceEquals(table.heldObject.Value, item) || !MarketStock.CanSell(item))
        {
            RecordShoppingNote(active, item, MarketLedger.ShoppingResult.Stock);
            return false;
        }

        int price = MarketPrice.GetSalePrice(item);
        int desired = offer.Purchase.Quantity;
        int quantity = MarketStock.Buy(active.Location, table, item, desired);
        if (quantity == 0)
            return false;

        long total = (long)quantity * price;
        var sale = new MarketLedger.Sale(Game1.year, Game1.seasonIndex, Game1.dayOfMonth, active.Buyer.Name,
            GardenProcessing.MarketId(item), item.DisplayName, item.Quality, total, quantity, active.Shop?.id.Value);
        Game1.MasterPlayer.Money = (int)Math.Min(int.MaxValue, Game1.MasterPlayer.Money + total);
        Ledger.RecordSale(active.Farm, sale, wish: offer.Purchase.Wish);
        if (!offer.Purchase.Exact)
            RecordShoppingNote(active, item, MarketLedger.ShoppingResult.Substitute);
        if (quantity < desired)
            RecordShoppingNote(active, item, MarketLedger.ShoppingResult.Stock);
        active.Shopping.RecordPurchase(offer.Purchase, quantity);
        Game1.showGlobalMessage(translation.Get("market-retail.sold", new
        {
            buyer = active.Buyer.displayName, item = sale.ItemName, sale.Price, sale.Quantity
        }));
        return true;
    }

    private void RecordShoppingNote(Visit active, Object item, MarketLedger.ShoppingResult result) =>
        Ledger.RecordShoppingNote(active.Farm, new MarketLedger.ShoppingNote(active.Buyer.Name, GardenProcessing.MarketId(item), item.DisplayName, result));

    private void FinishAllVisits()
    {
        foreach (Visit active in visits.Values.ToArray())
            FinishVisit(active, resumeSchedule: false);
    }

    private void FinishVisit(Visit active, bool resumeSchedule)
    {
        NPC buyer = active.Buyer;
        visits.Remove(buyer);
        Ledger.RecordDeparture(active.Farm, buyer.Name, active.Shopping);
        buyer.ignoreScheduleToday = active.OriginIgnoredSchedule;
        if (buyer.controller == active.Movement)
            buyer.controller = null;
        if (buyer.currentLocation != active.Location)
            return;

        buyer.Halt();
        Game1.warpCharacter(buyer, active.Origin, active.OriginPosition / Game1.tileSize);
        buyer.Position = active.OriginPosition;
        buyer.faceDirection(active.OriginFacing);
        buyer.speed = active.OriginSpeed;
        buyer.addedSpeed = active.OriginAddedSpeed;

        // A time skip may cross the resident's next departure while shopping.
        if (resumeSchedule && !buyer.ignoreScheduleToday
            && buyer.Schedule?.Keys.Where(time => time > active.DepartureTime && time <= Game1.timeOfDay)
            .OrderBy(time => time).FirstOrDefault() is > 0 and int missedDeparture)
        {
            buyer.lastAttemptedSchedule = Math.Min(active.ScheduleTime, missedDeparture - 1);
            buyer.checkSchedule(missedDeparture);
        }
    }

    private static IEnumerable<Offer> GetOffers(GameLocation location, MarketShopping shopping, HashSet<Furniture>? skipped,
        bool allowFallback)
    {
        foreach (Furniture table in location.furniture)
        {
            if (skipped?.Contains(table) != true && table.IsTable() && (location is not Farm || IsOpen(table))
                && table.heldObject.Value is Object item && MarketStock.CanSell(item)
                && shopping.ChoosePurchase(item, allowFallback) is MarketShopping.Purchase purchase)
            {
                int price = MarketPrice.GetSalePrice(item);
                int available = MarketStock.CountAvailable(location, table, item, purchase.Quantity, price);
                yield return new Offer(table, item, purchase, price, shopping.Rank(purchase, available));
            }
        }
    }

    private static CounterRoute? FindCounter(GameLocation location, Point start, MarketShopping shopping,
        HashSet<Furniture>? skipped = null, bool allowFallback = true)
    {
        foreach (var ranked in GetOffers(location, shopping, skipped, allowFallback).GroupBy(offer => offer.Rank).OrderBy(group => group.Key))
        {
            var counters = new Dictionary<Point, Offer>();
            foreach (Offer offer in ranked)
            {
                foreach (Point tile in CounterTiles(offer.Table))
                    counters.TryAdd(tile, offer);
            }
            if (FindRoute(location, start, counters.Keys, out Point counter) is Stack<Point> route)
                return new CounterRoute(counters[counter], counter, route);
        }
        return null;
    }

    private static CounterRoute? FindShopEntryCounter(GameLocation shop, Point insideDoor, MarketShopping shopping)
    {
        Point firstStep = insideDoor + new Point(0, -1);
        if (!IsWalkable(shop, firstStep))
            return null;

        CounterRoute? counter = FindCounter(shop, firstStep, shopping);
        if (counter is null)
            return null;

        counter.Path.Push(firstStep);
        return counter;
    }

    private static IEnumerable<Point> CounterTiles(Furniture table)
    {
        Point origin = table.TileLocation.ToPoint();
        int width = table.getTilesWide();
        int height = table.getTilesHigh();
        for (int x = 0; x < width; x++)
        {
            yield return origin + new Point(x, height);
            yield return origin + new Point(x, -1);
        }
        for (int y = 0; y < height; y++)
        {
            yield return origin + new Point(-1, y);
            yield return origin + new Point(width, y);
        }
    }

    private static int FaceTable(Point counter, Furniture table)
    {
        Point origin = table.TileLocation.ToPoint();
        if (counter.X < origin.X)
            return 1;
        if (counter.X >= origin.X + table.getTilesWide())
            return 3;
        return counter.Y < origin.Y ? 2 : 0;
    }

    internal static bool IsWalkable(GameLocation location, Point tile)
    {
        return location.isTileOnMap(tile) && !location.isOpenWater(tile.X, tile.Y)
            && location.doesTileHaveProperty(tile.X, tile.Y, "NPCBarrier", "Back") is null
            && !location.IsTileBlockedBy(tile.ToVector2(), CollisionMask.All & ~CollisionMask.Farmers, CollisionMask.All);
    }

    internal static Stack<Point>? FindRoute(GameLocation location, Point start, IEnumerable<Point> destinations, out Point destination)
    {
        var exits = location.warps.Select(warp => new Point(warp.X, warp.Y)).ToHashSet();
        HashSet<Point> targets = destinations.Where(tile => !exits.Contains(tile) && (tile == start || IsWalkable(location, tile))).ToHashSet();
        destination = default;
        if (targets.Count == 0)
            return null;

        var previous = new Dictionary<Point, Point>();
        var costs = new Dictionary<Point, int> { [start] = 0 };
        var blocked = new HashSet<Point>(exits);
        var queue = new PriorityQueue<Point, (int Cost, int Order)>();
        int order = 0;
        queue.Enqueue(start, (0, order++));
        Farm? farm = location as Farm;
        while (queue.TryDequeue(out Point tile, out var priority))
        {
            if (costs[tile] != priority.Cost)
                continue;
            if (targets.Contains(tile))
            {
                destination = tile;
                var path = new Stack<Point>();
                for (Point step = tile; step != start; step = previous[step])
                    path.Push(step);
                return path;
            }
            foreach (Point step in Steps)
            {
                Point next = tile + step;
                if (blocked.Contains(next))
                    continue;
                if (!costs.TryGetValue(next, out int knownCost))
                {
                    if (!IsWalkable(location, next))
                    {
                        blocked.Add(next);
                        continue;
                    }
                    knownCost = int.MaxValue;
                }
                int cost = priority.Cost + (farm is null || IsRoad(farm, next) ? 1 : 4);
                if (cost >= knownCost)
                    continue;
                costs[next] = cost;
                previous[next] = tile;
                queue.Enqueue(next, (cost, order++));
            }
        }
        return null;
    }

    private static bool IsRoad(Farm farm, Point tile) =>
        farm.doesTileHaveProperty(tile.X, tile.Y, "CommerceRoad", "Back") is not null
        || (farm.terrainFeatures.TryGetValue(tile.ToVector2(), out TerrainFeature? terrain) && terrain is Flooring);
}
