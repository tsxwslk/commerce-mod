using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.Pathfinding;

namespace CommerceMod;

internal sealed class MarketRetail
{
    private const string OpenKey = "tsxwslk.CommerceMod/StallOpen";
    private const int OpeningTime = 1200;
    private const int LastArrivalTime = 1500;
    private const int MinutesBetweenArrivals = 30;
    private const int MaxVisitMinutes = 150;

    private static readonly string[] Buyers = { "Lewis", "Linus" };
    private static readonly Point[] Steps = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
    private readonly ITranslationHelper translation;
    private Visit? visit;
    private int lastCheckTime = -1;

    internal MarketLedger Ledger { get; }

    private enum VisitStage { ToShop, ToCounter, ToShopExit, ToFarmExit }

    private sealed record Visit(Farm Farm, NPC Buyer, GameLocation Origin, Vector2 OriginPosition, int OriginFacing,
        Point Entrance, int Deadline, GameLocation Location, Point Destination, VisitStage Stage,
        PathFindController? Movement, GameLocation? Shop, Furniture? Table);

    internal MarketRetail(IModHelper helper)
    {
        translation = helper.Translation;
        Ledger = new MarketLedger(translation);
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) => Update();
        helper.Events.GameLoop.DayStarted += (_, _) => lastCheckTime = -1;
        helper.Events.GameLoop.DayEnding += (_, _) => FinishVisit();
        helper.Events.GameLoop.Saving += (_, _) => FinishVisit();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => visit = null;
    }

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

        if (visit is Visit active)
        {
            UpdateVisit(active);
            return;
        }

        if (Game1.timeOfDay is < OpeningTime or > LastArrivalTime || lastCheckTime == Game1.timeOfDay
            || Game1.eventUp || !Game1.shouldTimePass())
            return;

        lastCheckTime = Game1.timeOfDay;
        if (Utility.isFestivalDay() || Utility.IsPassiveFestivalDay())
            return;

        Farm farm = Game1.getFarm();
        MarketLedger.Day day = Ledger.GetToday(farm);
        int now = Utility.ConvertTimeToMinutes(Game1.timeOfDay);
        if (Buyers.All(day.Visitors.Contains)
            || (day.LastArrivalMinute is int lastArrival && now - lastArrival < MinutesBetweenArrivals))
            return;

        TryStartVisit(farm, now, day.Visitors);
    }

    private void TryStartVisit(Farm farm, int now, IReadOnlyCollection<string> visitors)
    {
        if (!farm.TryGetMapPropertyAs("BusStopEntry", out Point entrance, false) || !IsWalkable(farm, entrance))
            return;

        GameLocation? shop = ProduceShop.GetInterior(farm);
        Stack<Point>? route = null;
        Point destination = default;
        Furniture? table = null;
        if (shop is not null && ProduceShop.IsOpen(shop) && ProduceShop.GetInsideDoor(shop) is Point insideDoor
            && IsWalkable(shop, insideDoor) && FindRoute(shop, insideDoor, GetCounters(shop).Keys, out _) is not null)
            route = FindRoute(farm, entrance, new[] { ProduceShop.GetOutsideDoor(farm) }, out destination);

        if (route is null)
        {
            shop = null;
            Dictionary<Point, Furniture> counters = GetCounters(farm);
            route = FindRoute(farm, entrance, counters.Keys, out destination);
            if (route is not null)
                table = counters[destination];
        }
        if (route is null)
            return;

        foreach (string name in Buyers)
        {
            if (visitors.Contains(name))
                continue;

            NPC? buyer = Game1.getCharacterFromName(name);
            if (buyer?.currentLocation is not GameLocation origin || origin == farm || buyer.IsInvisible
                || buyer.isMarried() || buyer.isSleeping.Value || buyer.ignoreScheduleToday || buyer.isMoving()
                || buyer.controller is not null || buyer.temporaryController is not null
                || buyer.doingEndOfRouteAnimation.Value || buyer.IsWalkingInSquare || buyer.Schedule is null)
                continue;

            int nextAppointment = buyer.Schedule.Keys.Where(time => time > Game1.timeOfDay && time < 2600)
                .Select(Utility.ConvertTimeToMinutes).DefaultIfEmpty(now + MaxVisitMinutes + 10).Min();
            int deadline = Math.Min(now + MaxVisitMinutes, nextAppointment - 10);
            if (deadline - now < 60)
                continue;

            Vector2 startPosition = buyer.Position;
            int startFacing = buyer.FacingDirection;
            buyer.ignoreScheduleToday = true;
            WarpBuyer(buyer, farm, entrance);
            var arrival = new Visit(farm, buyer, origin, startPosition, startFacing, entrance, deadline, farm, destination,
                shop is null ? VisitStage.ToCounter : VisitStage.ToShop, null, shop, table);
            Move(arrival, farm, route, destination, arrival.Stage, table);
            Ledger.RecordArrival(farm, buyer.Name, now);
            return;
        }
    }

    private void UpdateVisit(Visit active)
    {
        if (active.Buyer.currentLocation != active.Location || active.Movement?.pausedTimer >= 5000
            || Utility.ConvertTimeToMinutes(Game1.timeOfDay) >= active.Deadline)
        {
            FinishVisit();
            return;
        }

        if ((active.Movement is not null && active.Buyer.controller == active.Movement) || Game1.eventUp || !Game1.shouldTimePass())
            return;

        if (active.Movement?.pathToEndPoint.Count > 0 || active.Buyer.TilePoint != active.Destination)
        {
            FinishVisit();
            return;
        }

        switch (active.Stage)
        {
            case VisitStage.ToShop:
                EnterShop(active);
                break;
            case VisitStage.ToCounter:
                SellAtCounter(active);
                if (active.Shop is null)
                    WalkToExit(active, active.Farm, active.Entrance, VisitStage.ToFarmExit);
                else if (ProduceShop.GetInsideDoor(active.Shop) is Point insideDoor)
                    WalkToExit(active, active.Shop, insideDoor, VisitStage.ToShopExit);
                else
                    FinishVisit();
                break;
            case VisitStage.ToShopExit:
                if (ProduceShop.GetInterior(active.Farm) != active.Shop)
                {
                    FinishVisit();
                    break;
                }
                Point outsideDoor = ProduceShop.GetOutsideDoor(active.Farm);
                if (!IsWalkable(active.Farm, outsideDoor))
                {
                    FinishVisit();
                    break;
                }
                WarpBuyer(active.Buyer, active.Farm, outsideDoor);
                visit = active with { Location = active.Farm };
                WalkToExit(visit, active.Farm, active.Entrance, VisitStage.ToFarmExit);
                break;
            case VisitStage.ToFarmExit:
                FinishVisit();
                break;
        }
    }

    private void EnterShop(Visit active)
    {
        if (active.Shop is GameLocation shop && ProduceShop.GetInterior(active.Farm) == shop && ProduceShop.IsOpen(shop)
            && active.Destination == ProduceShop.GetOutsideDoor(active.Farm)
            && ProduceShop.GetInsideDoor(shop) is Point insideDoor && IsWalkable(shop, insideDoor))
        {
            Dictionary<Point, Furniture> counters = GetCounters(shop);
            if (FindRoute(shop, insideDoor, counters.Keys, out Point counter) is Stack<Point> route)
            {
                WarpBuyer(active.Buyer, shop, insideDoor);
                Move(active, shop, route, counter, VisitStage.ToCounter, counters[counter]);
                return;
            }
        }
        WalkToExit(active, active.Farm, active.Entrance, VisitStage.ToFarmExit);
    }

    private void WalkToExit(Visit active, GameLocation location, Point exit, VisitStage stage)
    {
        Stack<Point>? route = FindRoute(location, active.Buyer.TilePoint, new[] { exit }, out _);
        if (route is null)
        {
            FinishVisit();
            return;
        }

        Move(active, location, route, exit, stage);
    }

    private void Move(Visit active, GameLocation location, Stack<Point> route, Point destination, VisitStage stage, Furniture? table = null)
    {
        int facing = table is not null ? FaceTable(destination, table) : 1;
        PathFindController? movement = route.Count > 0 ? CreateMovement(route, active.Buyer, location, facing) : null;
        visit = active with { Location = location, Destination = destination, Stage = stage, Movement = movement, Table = table };
        active.Buyer.controller = movement;
        active.Buyer.speed = 4;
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

    private void SellAtCounter(Visit active)
    {
        if (active.Table is not Furniture table || !CounterTiles(table).Contains(active.Destination))
            return;
        var item = table.heldObject.Value;
        bool open = active.Shop is GameLocation shop
            ? ProduceShop.GetInterior(active.Farm) == shop && ProduceShop.IsOpen(shop)
            : IsOpen(table);
        if (!open || !MarketStock.CanSell(item))
            return;

        int price = MarketPrice.GetSalePrice(item!);
        var sale = new MarketLedger.Sale(Game1.year, Game1.seasonIndex, Game1.dayOfMonth, active.Buyer.Name,
            item!.QualifiedItemId, item.DisplayName, item.Quality, price);
        if (MarketStock.TakeForSale(active.Location, table) is null)
            return;

        Game1.MasterPlayer.Money += price;
        Ledger.RecordSale(active.Farm, sale);
        Game1.showGlobalMessage(translation.Get("market-retail.sold", new
        {
            buyer = active.Buyer.displayName, item = sale.ItemName, sale.Price
        }));
    }

    private void FinishVisit()
    {
        if (visit is not Visit active)
            return;

        visit = null;
        NPC buyer = active.Buyer;
        buyer.ignoreScheduleToday = false;
        if (buyer.controller == active.Movement)
            buyer.controller = null;
        if (buyer.currentLocation != active.Location)
            return;

        buyer.Halt();
        Game1.warpCharacter(buyer, active.Origin, active.OriginPosition / Game1.tileSize);
        buyer.Position = active.OriginPosition;
        buyer.faceDirection(active.OriginFacing);
    }

    private static Dictionary<Point, Furniture> GetCounters(GameLocation location)
    {
        var counters = new Dictionary<Point, Furniture>();
        foreach (Furniture table in location.furniture)
        {
            if (!table.IsTable() || (location is Farm && !IsOpen(table)) || !MarketStock.CanSell(table.heldObject.Value))
                continue;
            foreach (Point tile in CounterTiles(table))
                counters.TryAdd(tile, table);
        }
        return counters;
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

    private static bool IsWalkable(GameLocation location, Point tile)
    {
        return location.isTileOnMap(tile) && !location.isOpenWater(tile.X, tile.Y)
            && location.doesTileHaveProperty(tile.X, tile.Y, "NPCBarrier", "Back") is null
            && !location.IsTileBlockedBy(tile.ToVector2(), CollisionMask.All & ~CollisionMask.Farmers, CollisionMask.All);
    }

    private static Stack<Point>? FindRoute(GameLocation location, Point start, IEnumerable<Point> destinations, out Point destination)
    {
        var exits = location.warps.Select(warp => new Point(warp.X, warp.Y)).ToHashSet();
        HashSet<Point> targets = destinations.Where(tile => !exits.Contains(tile) && IsWalkable(location, tile)).ToHashSet();
        destination = default;
        if (targets.Count == 0)
            return null;

        var previous = new Dictionary<Point, Point> { [start] = start };
        var visited = new HashSet<Point> { start };
        var queue = new Queue<Point>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out Point tile))
        {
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
                if (visited.Add(next) && !exits.Contains(next) && IsWalkable(location, next))
                {
                    previous[next] = tile;
                    queue.Enqueue(next);
                }
            }
        }
        return null;
    }
}
