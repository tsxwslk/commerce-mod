using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.Pathfinding;

namespace CommerceMod;

internal sealed class MarketRetail
{
    private const string OpenKey = "tsxwslk.CommerceMod/StallOpen";
    private const string VisitDayKey = "tsxwslk.CommerceMod/MarketVisitDay";
    private const string SaleKey = "tsxwslk.CommerceMod/LastMarketSale";
    private const int OpeningTime = 1200;
    private const int LastArrivalTime = 1500;
    private const int MaxVisitMinutes = 150;

    private static readonly string[] Buyers = { "Lewis", "Linus" };
    private static readonly Point[] Steps = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
    private readonly ITranslationHelper translation;
    private Visit? visit;
    private int lastCheckTime = -1;

    private sealed record Sale(int Year, int Season, int Day, string Buyer, string ItemId, string ItemName, int Quality, int Price);
    private sealed record Visit(Farm Farm, NPC Buyer, GameLocation Origin, Vector2 OriginPosition, int OriginFacing,
        Point Entrance, int Deadline, Furniture Table, Point Counter, PathFindController Movement, bool Leaving = false);

    internal MarketRetail(IModHelper helper)
    {
        translation = helper.Translation;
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
        if (GetFacingTable() == table)
            table.modData[OpenKey] = IsOpen(table) ? "0" : "1";
    }

    internal string GetLastSaleText()
    {
        if (Game1.getFarm().modData.TryGetValue(SaleKey, out string? data))
        {
            try
            {
                if (JsonSerializer.Deserialize<Sale>(data) is Sale sale)
                {
                    string date = Utility.getDateStringFor(sale.Day, sale.Season, sale.Year);
                    string buyer = Game1.getCharacterFromName(sale.Buyer)?.displayName ?? sale.Buyer;
                    return translation.Get("market-retail.receipt", new
                    {
                        date, buyer, item = sale.ItemName,
                        quality = translation.Get($"market-retail.quality-{sale.Quality}").ToString(), sale.Price
                    });
                }
            }
            catch (JsonException)
            {
                // The next successful sale will replace an unreadable receipt.
            }
        }
        return translation.Get("market-retail.no-sales");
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
        string day = Game1.Date.TotalDays.ToString();
        if (farm.modData.TryGetValue(VisitDayKey, out string? lastVisit) && lastVisit == day)
            return;

        if (TryStartVisit(farm))
            farm.modData[VisitDayKey] = day;
    }

    private bool TryStartVisit(Farm farm)
    {
        if (!farm.TryGetMapPropertyAs("BusStopEntry", out Point entrance, false))
            return false;

        Dictionary<Point, Furniture> counters = GetCounters(farm);
        if (counters.Count == 0 || !IsWalkable(farm, entrance))
            return false;

        int now = Utility.ConvertTimeToMinutes(Game1.timeOfDay);
        foreach (string name in Buyers)
        {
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

            Stack<Point>? route = FindRoute(farm, entrance, counters.Keys, out Point counter);
            if (route is null)
                return false;

            Vector2 startPosition = buyer.Position;
            int startFacing = buyer.FacingDirection;
            Furniture table = counters[counter];
            var movement = CreateMovement(route, buyer, farm, FaceTable(counter, table));

            buyer.ignoreScheduleToday = true;
            Game1.warpCharacter(buyer, farm, entrance.ToVector2());
            buyer.setTileLocation(entrance.ToVector2());
            buyer.controller = movement;
            buyer.speed = 4;
            visit = new Visit(farm, buyer, origin, startPosition, startFacing, entrance, deadline, table, counter, movement);
            return true;
        }
        return false;
    }

    private void UpdateVisit(Visit active)
    {
        if (active.Buyer.currentLocation != active.Farm || active.Movement.pausedTimer >= 5000
            || Utility.ConvertTimeToMinutes(Game1.timeOfDay) >= active.Deadline)
        {
            FinishVisit();
            return;
        }

        if (active.Buyer.controller == active.Movement || Game1.eventUp || !Game1.shouldTimePass())
            return;

        Point target = active.Leaving ? active.Entrance : active.Counter;
        if (active.Movement.pathToEndPoint.Count != 0 || active.Buyer.TilePoint != target || active.Leaving)
        {
            FinishVisit();
            return;
        }

        visit = active with { Leaving = true };
        SellAtCounter(active);
        Stack<Point>? route = FindRoute(active.Farm, active.Buyer.TilePoint, new[] { active.Entrance }, out _);
        if (route is null)
        {
            FinishVisit();
            return;
        }

        var movement = CreateMovement(route, active.Buyer, active.Farm, 1);
        visit = active with { Leaving = true, Movement = movement };
        active.Buyer.controller = movement;
        active.Buyer.speed = 4;
    }

    private static PathFindController CreateMovement(Stack<Point> path, NPC buyer, Farm farm, int facing)
    {
        // A zero endpoint keeps the game from skipping the walk when nobody is on the farm.
        return new PathFindController(path, farm, buyer, Point.Zero)
        {
            finalFacingDirection = facing,
            nonDestructivePathing = true
        };
    }

    private void SellAtCounter(Visit active)
    {
        Furniture table = active.Table;
        var item = table.heldObject.Value;
        if (!IsOpen(table) || !CounterTiles(table).Contains(active.Counter) || !MarketStock.CanSell(item))
            return;

        int price = MarketStock.GetPrice(item!);
        var sale = new Sale(Game1.year, Game1.seasonIndex, Game1.dayOfMonth, active.Buyer.Name,
            item!.QualifiedItemId, item.DisplayName, item.Quality, price);
        string receipt = JsonSerializer.Serialize(sale);
        if (MarketStock.TakeForSale(active.Farm, table) is null)
            return;

        Game1.MasterPlayer.Money += price;
        active.Farm.modData[SaleKey] = receipt;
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
        if (buyer.currentLocation != active.Farm)
            return;

        buyer.Halt();
        Game1.warpCharacter(buyer, active.Origin, active.OriginPosition / Game1.tileSize);
        buyer.Position = active.OriginPosition;
        buyer.faceDirection(active.OriginFacing);
    }

    private static Dictionary<Point, Furniture> GetCounters(Farm farm)
    {
        var counters = new Dictionary<Point, Furniture>();
        foreach (Furniture table in farm.furniture)
        {
            if (!IsOpen(table) || !MarketStock.CanSell(table.heldObject.Value))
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

    private static bool IsWalkable(Farm farm, Point tile)
    {
        return farm.isTileOnMap(tile) && !farm.isOpenWater(tile.X, tile.Y)
            && farm.doesTileHaveProperty(tile.X, tile.Y, "NPCBarrier", "Back") is null
            && !farm.IsTileBlockedBy(tile.ToVector2(), CollisionMask.All & ~CollisionMask.Farmers, CollisionMask.All);
    }

    private static Stack<Point>? FindRoute(Farm farm, Point start, IEnumerable<Point> destinations, out Point destination)
    {
        HashSet<Point> targets = destinations.Where(tile => IsWalkable(farm, tile)).ToHashSet();
        destination = default;
        if (targets.Count == 0)
            return null;

        var exits = farm.warps.Select(warp => new Point(warp.X, warp.Y)).ToHashSet();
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
                if (visited.Add(next) && !exits.Contains(next) && IsWalkable(farm, next))
                {
                    previous[next] = tile;
                    queue.Enqueue(next);
                }
            }
        }
        return null;
    }
}
