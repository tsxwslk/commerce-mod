using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Locations;
using StardewValley.Objects;
using Object = StardewValley.Object;

namespace CommerceMod;

internal sealed class RestaurantGuests
{
    internal const string LunchBuyerPrefix = "tsxwslk.CommerceMod_LunchGuest";
    internal const string DinnerBuyerPrefix = "tsxwslk.CommerceMod_DinnerGuest";
    internal const string BarBuyerPrefix = "tsxwslk.CommerceMod_BarGuest";
    private const int ArrivalInterval = 10;
    private const int DinnerArrivalInterval = 2 * ArrivalInterval;
    private const int DrinkShopInterval = 2 * ArrivalInterval;
    private const int MealMinutes = 30;
    private const int LunchGuestLimit = 12;
    private const int DinnerGuestLimit = 10;
    private const int DinnerOutfitOffset = LunchGuestLimit;
    private const int BarOutfitOffset = LunchGuestLimit + DinnerGuestLimit + 2;
    private const float WalkingSpeed = 320f;
    private const string PlaceSetting = "Mods/tsxwslk.CommerceMod/PlaceSetting";
    private static readonly Point[] Steps = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };
    private static readonly Point[] WaitingSpots = { new(-1, -2), new(1, -2), new(-2, -2), new(2, -2), new(-2, -3), new(2, -3) };
    private static readonly int[] WalkStride = { 1, 0, 2, 0 };
    private static RestaurantGuests instance = null!;
    private readonly MarketLedger ledger;
    private Texture2D? placeSetting;
    private Texture2D? barDrinks;
    private readonly List<Guest> guests = new();
    private readonly Dictionary<Guid, (int Minute, int Visits)> drinkVisits = new();
    private readonly MealService[] services =
    {
        new(12 * 60, 15 * 60, LunchBuyerPrefix, 0, LunchGuestLimit),
        new(18 * 60, 21 * 60, DinnerBuyerPrefix, DinnerOutfitOffset, DinnerGuestLimit, DepartureInterval: DinnerArrivalInterval),
        new(Utility.ConvertTimeToMinutes(BusinessHours.Earliest), Utility.ConvertTimeToMinutes(BusinessHours.Latest) - ArrivalInterval,
            BarBuyerPrefix, BarOutfitOffset, AtBar: true)
    };
    private readonly MealService[] drinksFirst;
    private int lastObservedMinute = -1;

    private enum Stage { FromBus, ToDoor, Waiting, ToChair, Eating, ToExit, ToBus, Leaving }

    private sealed record Outfit(bool Male, int Hair, Color HairColor, int Skin, string Shirt, string Pants, Color PantsColor,
        int Hat = -1, int Accessory = -1, string Shoes = "2");

    // The first eight outfits came from the approved preview. Later entries expand the same style with distinct vanilla clothing combinations.
    private static readonly Outfit[] Outfits =
    {
        new(true, 6, new(115, 63, 35), 2, "1002", "0", new(58, 80, 114), 1),
        new(false, 22, new(137, 75, 46), 2, "1008", "2", new(99, 71, 116), Shoes: "4"),
        new(true, 9, new(63, 43, 39), 7, "1020", "0", new(83, 70, 57), Accessory: 6, Shoes: "3"),
        new(false, 24, new(58, 40, 34), 5, "1024", "0", new(49, 65, 91), Shoes: "3"),
        new(true, 11, new(78, 48, 34), 4, "1032", "0", new(45, 56, 68), 0),
        new(false, 36, new(112, 57, 39), 4, "1044", "4", new(107, 67, 51)),
        new(true, 1, new(168, 102, 48), 0, "1016", "0", new(64, 95, 66), Shoes: "5"),
        new(false, 39, new(174, 121, 54), 0, "1039", "2", new(46, 76, 85), 5),
        new(true, 22, new(80, 48, 34), 3, "1008", "0", new(88, 73, 57), Shoes: "4"),
        new(false, 6, new(138, 83, 54), 3, "1020", "4", new(125, 74, 63), Accessory: 6),
        new(true, 24, new(55, 42, 37), 5, "1024", "0", new(63, 75, 86), 5, Shoes: "3"),
        new(false, 9, new(174, 109, 55), 5, "1032", "2", new(109, 72, 111), Shoes: "5"),
        new(true, 36, new(123, 67, 42), 4, "1044", "0", new(112, 73, 48), Accessory: 6, Shoes: "4"),
        new(false, 11, new(79, 48, 35), 4, "1016", "4", new(61, 88, 103), 1, Shoes: "3"),
        new(true, 39, new(171, 112, 58), 1, "1039", "0", new(70, 91, 64), 0, Shoes: "5"),
        new(false, 1, new(118, 68, 44), 1, "1002", "2", new(117, 65, 72), Accessory: 6, Shoes: "4"),
        new(true, 22, new(146, 81, 52), 6, "1032", "0", new(73, 72, 94), Shoes: "3"),
        new(false, 24, new(60, 43, 38), 6, "1008", "4", new(74, 97, 72), 5, Shoes: "5"),
        new(true, 6, new(68, 49, 40), 0, "1024", "0", new(116, 75, 57), 1, Accessory: 6),
        new(false, 36, new(147, 86, 52), 0, "1020", "2", new(66, 81, 117), Shoes: "3"),
        new(true, 11, new(173, 116, 65), 2, "1008", "0", new(54, 89, 78), 5, Shoes: "5"),
        new(false, 39, new(79, 52, 42), 2, "1044", "4", new(132, 91, 54), Accessory: 6, Shoes: "4"),
        new(true, 1, new(102, 64, 43), 7, "1039", "0", new(90, 78, 58), Shoes: "3"),
        new(false, 22, new(166, 103, 62), 7, "1016", "2", new(76, 94, 107), 0, Shoes: "5"),
        new(true, 24, new(137, 76, 49), 3, "1002", "0", new(83, 65, 94), 5, Shoes: "4"),
        new(false, 6, new(91, 57, 43), 3, "1024", "4", new(93, 111, 86), Shoes: "3"),
        new(true, 36, new(188, 131, 72), 5, "1020", "0", new(119, 77, 54), Shoes: "5"),
        new(false, 11, new(134, 75, 46), 5, "1039", "2", new(93, 69, 113), 1, Accessory: 6),
        new(true, 39, new(88, 55, 43), 1, "1044", "0", new(58, 83, 105), 0),
        new(false, 1, new(180, 121, 66), 1, "1032", "4", new(119, 79, 66), Shoes: "4"),
        new(true, 9, new(117, 70, 50), 6, "1016", "0", new(68, 92, 78), 1, Shoes: "3"),
        new(false, 24, new(108, 65, 46), 6, "1002", "2", new(58, 84, 115), 5, Shoes: "5"),
        new(true, 22, new(181, 124, 73), 4, "1024", "0", new(123, 81, 60), Shoes: "4"),
        new(false, 39, new(63, 45, 39), 4, "1032", "4", new(95, 77, 119), Accessory: 6, Shoes: "3"),
        new(true, 24, new(76, 53, 44), 2, "1008", "0", new(102, 78, 58), Accessory: 6, Shoes: "5"),
        new(false, 9, new(183, 125, 67), 2, "1044", "2", new(66, 93, 108), 0, Shoes: "4")
    };

    private sealed record Seat(Furniture Chair, Furniture? Table, Vector2 TilePosition, int Facing, Vector2 Plate, int Size, bool Spaced)
    {
        internal Point Tile => TilePosition.ToPoint();
        internal Vector2 PixelPosition => TilePosition * Game1.tileSize;
        internal bool IsArmchair => Chair.furniture_type.Value == Furniture.armchair;
    }
    private sealed record Entrance(GameLocation Bus, Point BusStart, Point BusDoor, Farm Farm, Point FarmDoor);

    private sealed record MealService(int FirstDeparture, int LastDeparture, string BuyerPrefix, int OutfitOffset, int GuestLimit = int.MaxValue,
        bool AtBar = false, int DepartureInterval = ArrivalInterval)
    {
        internal int Dispatched;
        internal int LastAttempt = -1;
        internal int LastDispatch = -1;

        internal void ResetDepartureTimes()
        {
            LastAttempt = -1;
            LastDispatch = -1;
        }
    }

    private sealed class Guest
    {
        internal int Index { get; }
        internal int MenuOffset { get; init; }
        internal string Buyer { get; }
        internal Farmer Model { get; }
        internal Entrance Entrance { get; }
        internal Building Building { get; }
        internal GameLocation Room { get; }
        internal GameLocation Location;
        internal Vector2 Position;
        internal Point Tile => (Position / Game1.tileSize).ToPoint();
        internal Stage Stage;
        internal Stack<Point> Path = new();
        internal Point Destination;
        internal Seat? Seat;
        internal Point ChairApproach;
        internal Point? WaitingTile;
        internal Object? Food;
        internal int Facing = 3;
        internal int WaitUntil;
        internal float WalkTime;

        internal Guest(int index, string buyer, Farmer model, Entrance entrance, Building building, GameLocation room)
        {
            Index = index;
            Buyer = buyer;
            Model = model;
            Entrance = entrance;
            Building = building;
            Room = room;
            Location = entrance.Bus;
            Position = entrance.BusStart.ToVector2() * Game1.tileSize;
        }
    }

    // A steady stream of café customers can keep the road busy all day. Yield to
    // villagers once a guest is clear of the entrance, not only after reaching a shop.
    internal static bool AtFarmEntrance => instance.guests.Any(guest => guest.Stage switch
    {
        Stage.FromBus => MarketRetail.NearEntrance(guest.Position, guest.Entrance.BusDoor),
        Stage.ToDoor or Stage.ToBus => MarketRetail.NearEntrance(guest.Position, guest.Entrance.FarmDoor),
        _ => false
    });

    internal RestaurantGuests(IModHelper helper, MarketRetail retail, string modId)
    {
        // Lunch and dinner never overlap. Reverse the order to give drinks alternating priority.
        drinksFirst = services.Reverse().ToArray();
        ledger = retail.Ledger;
        instance = this;
        helper.Events.GameLoop.UpdateTicked += (_, _) =>
            Update((float)Game1.currentGameTime.ElapsedGameTime.TotalSeconds, retail.AtFarmEntrance);
        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            var content = helper.GameContent;
            Texture2D? Load(string name) => content.DoesAssetExist<Texture2D>(content.ParseAssetName(name))
                ? content.Load<Texture2D>(name) : null;
            placeSetting = Load(PlaceSetting);
            barDrinks = Load("Mods/tsxwslk.CommerceMod/BarDrinks");
        };
        helper.Events.GameLoop.DayStarted += (_, _) => Reset();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Reset();
        var harmony = new Harmony(modId);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameLocation), "drawCharacters"),
            postfix: new HarmonyMethod(typeof(RestaurantGuests), nameof(DrawGuests)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Furniture), nameof(Furniture.draw),
                new[] { typeof(SpriteBatch), typeof(int), typeof(int), typeof(float) }),
            transpiler: new HarmonyMethod(typeof(RestaurantGuests), nameof(DrawOccupiedChair)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Furniture), nameof(Furniture.AddSittingFarmer)),
            postfix: new HarmonyMethod(typeof(RestaurantGuests), nameof(CheckAssignedSeat)));
    }

    private void Reset()
    {
        foreach (Guest guest in guests)
            guest.Model.unload();
        guests.Clear();
        drinkVisits.Clear();
        foreach (MealService service in services)
        {
            service.Dispatched = 0;
            service.ResetDepartureTimes();
        }
        lastObservedMinute = -1;
    }

    private void Update(float elapsed, bool retailAtEntrance)
    {
        if (!MarketStock.IsCommerceFarmHost() || Game1.eventUp || !Game1.shouldTimePass())
            return;

        int now = Utility.ConvertTimeToMinutes(Game1.timeOfDay);
        if (now < lastObservedMinute)
        {
            drinkVisits.Clear();
            foreach (MealService service in services)
                service.ResetDepartureTimes();
            foreach (Guest guest in guests)
            {
                if (guest.Stage is Stage.Waiting or Stage.Eating)
                    guest.WaitUntil -= lastObservedMinute - now;
            }
        }
        lastObservedMinute = now;
        if (!retailAtEntrance && !guests.Any(guest => guest.Stage is Stage.FromBus or Stage.ToDoor))
        {
            var priority = now % DrinkShopInterval == ArrivalInterval ? drinksFirst : services;
            foreach (MealService service in priority)
            {
                if (TryDispatch(service, now))
                    break;
            }
        }

        elapsed = Math.Clamp(elapsed, 0, 0.1f);
        for (int i = 0; i < guests.Count;)
        {
            if (Advance(guests[i], now, elapsed, retailAtEntrance))
                i++;
            else
            {
                guests[i].Model.unload();
                guests.RemoveAt(i);
            }
        }
    }

    private bool TryDispatch(MealService service, int now)
    {
        if (now < service.FirstDeparture || now > service.LastDeparture || now == service.LastAttempt
            || (now - service.FirstDeparture) % service.DepartureInterval >= ArrivalInterval
            || now - service.LastDispatch < service.DepartureInterval || service.Dispatched >= service.GuestLimit)
            return false;

        service.LastAttempt = now;
        if (!MarketShopping.IsShoppingDay())
            return false;

        int outfit = (Game1.dayOfMonth - 1 + service.OutfitOffset + service.Dispatched) % Outfits.Length;
        // A full day of drinks can wrap the outfit list. Never reuse a model still on the map.
        for (int i = 0; i < Outfits.Length; i++, outfit = (outfit + 1) % Outfits.Length)
        {
            if (guests.Any(guest => guest.Index == outfit))
                continue;
            if (!TryStartVisit(outfit, service))
                return false;
            service.Dispatched++;
            service.LastDispatch = now;
            return true;
        }
        return false;
    }

    private bool TryStartVisit(int index, MealService service)
    {
        Farm farm = Game1.getFarm();
        int now = Utility.ConvertTimeToMinutes(Game1.timeOfDay);
        var buildings = FarmRestaurant.GetBuildings(farm).Where(building => FarmRestaurant.IsBar(building) == service.AtBar);
        // A quiet branch gets the next turn even if everyone has already gone home.
        var ordered = service.AtBar
            ? buildings.Where(b => now - drinkVisits.GetValueOrDefault(b.id.Value).Minute >= DrinkShopInterval)
                .OrderBy(b => drinkVisits.GetValueOrDefault(b.id.Value).Minute)
            : buildings.OrderBy(b => guests.Count(guest => guest.Building == b));
        var candidates = ordered.Select(b => (Building: b, Room: FarmRestaurant.GetRoom(b)))
            .Where(pair => pair.Room is not null && FarmRestaurant.IsOpen(pair.Room) && FarmRestaurant.HasFood(pair.Room))
            .ToArray();
        if (candidates.Length == 0)
            return false;

        if (Game1.getLocationFromName("BusStop") is not GameLocation bus
            || !farm.TryGetMapPropertyAs("BusStopEntry", out Point farmDoor, false)
            || !MarketRetail.IsWalkable(farm, farmDoor)
            || farm.warps.FirstOrDefault(warp => warp.TargetName == bus.Name) is not Warp warp)
            return false;

        var busDoor = new Point(warp.TargetX, warp.TargetY);
        Point busStart = busDoor + new Point(8, 0);
        Stack<Point>? path = null;
        if (bus is BusStop stop && Game1.MasterPlayer.mailReceived.Contains("ccVault") && stop.busMotion == Vector2.Zero)
        {
            // The vanilla bus drops the player on the tile below its passenger door.
            Point passengerStep = (stop.busPosition / Game1.tileSize).ToPoint() + new Point(1, 4);
            if (MarketRetail.IsWalkable(bus, passengerStep))
                path = MarketRetail.FindRoute(bus, passengerStep, new[] { busDoor }, out _);
            if (path is not null)
                busStart = passengerStep;
        }
        if (path is null && MarketRetail.IsWalkable(bus, busStart))
            path = MarketRetail.FindRoute(bus, busStart, new[] { busDoor }, out _);
        if (path is null)
            return false;

        var entrance = new Entrance(bus, busStart, busDoor, farm, farmDoor);
        foreach (var (building, room) in candidates)
        {
            if (room is null || FarmShop.GetInsideDoor(room) is not Point inside
                || !MarketRetail.IsWalkable(room, inside)
                || !FindSeats(room).Any(seat => MarketRetail.FindRoute(room, inside, ApproachTiles(seat, inside), out _) is not null)
                || MarketRetail.FindRoute(farm, farmDoor, new[] { FarmShop.GetOutsideDoor(building) }, out _) is null)
                continue;

            int menuOffset = index;
            if (service.AtBar)
            {
                // Rotate each branch's menu independently of the shared outfit sequence.
                int visits = drinkVisits.GetValueOrDefault(building.id.Value).Visits;
                menuOffset = Game1.dayOfMonth - 1 + visits;
                drinkVisits[building.id.Value] = (now, visits + 1);
            }
            Farmer model = CreateModel(Outfits[index]);
            guests.Add(new Guest(index, service.BuyerPrefix + (service.Dispatched + 1), model, entrance, building, room)
            {
                MenuOffset = menuOffset, Stage = Stage.FromBus, Path = path, Destination = busDoor
            });
            return true;
        }
        return false;
    }

    private bool Advance(Guest guest, int now, float elapsed, bool retailAtEntrance)
    {
        bool roomExists = guest.Entrance.Farm.buildings.Contains(guest.Building)
            && FarmRestaurant.GetRoom(guest.Building) == guest.Room;
        bool isOpen = roomExists && FarmRestaurant.IsOpen(guest.Room);
        bool arriving = guest.Stage is Stage.FromBus or Stage.ToDoor or Stage.Waiting or Stage.ToChair;
        if (!isOpen && arriving)
            return Leave(guest);

        if (guest.Path.TryPeek(out Point step))
        {
            if (guest.Position == guest.Tile.ToVector2() * Game1.tileSize && !MarketRetail.IsWalkable(guest.Location, step))
            {
                if (Move(guest, guest.Stage, guest.Destination))
                    return true;
                return arriving && Leave(guest);
            }
            if (WalkTowards(guest, step.ToVector2() * Game1.tileSize, elapsed))
                guest.Path.Pop();
            return true;
        }

        switch (guest.Stage)
        {
            case Stage.FromBus:
                // A shopper may have arrived while this guest was walking from the bus.
                if (retailAtEntrance)
                    return true;
                if (!MarketRetail.IsWalkable(guest.Entrance.Farm, guest.Entrance.FarmDoor))
                    return Leave(guest);
                Enter(guest, guest.Entrance.Farm, guest.Entrance.FarmDoor);
                return Move(guest, Stage.ToDoor, FarmShop.GetOutsideDoor(guest.Building)) || Leave(guest);
            case Stage.ToDoor:
                if (FarmShop.GetInsideDoor(guest.Room) is not Point door || !MarketRetail.IsWalkable(guest.Room, door))
                    return Leave(guest);
                var threshold = FarmShop.GetOutsideDoor(guest.Building).ToVector2() * Game1.tileSize - Vector2.UnitY * (Game1.tileSize / 2f);
                return !WalkTowards(guest, threshold, elapsed) || EnterRestaurant(guest, door, now);
            case Stage.Waiting:
                return (FarmRestaurant.HasFood(guest.Room) && (ReserveSeat(guest) || now < guest.WaitUntil)) || Leave(guest);
            case Stage.ToChair:
                if (guest.Seat is not Seat seat || !SeatInPlace(guest.Room, seat)
                    || seat.Chair.GetSittingFarmerCount() >= seat.Chair.GetSeatCapacity())
                    return ReserveSeat(guest) || MoveToWaitingSpot(guest, now) || Leave(guest);
                if (!Serve(guest, now))
                    return Leave(guest);
                guest.Position = seat.PixelPosition;
                guest.Facing = seat.Facing;
                return true;
            case Stage.Eating:
                return (roomExists && now < guest.WaitUntil && guest.Seat is Seat mealSeat
                    && SeatInPlace(guest.Room, mealSeat)) || Leave(guest);
            case Stage.ToExit:
                Point outside = FarmShop.GetOutsideDoor(guest.Building);
                if (!roomExists || !MarketRetail.IsWalkable(guest.Entrance.Farm, outside))
                    return false;
                Enter(guest, guest.Entrance.Farm, outside);
                return Move(guest, Stage.ToBus, guest.Entrance.FarmDoor);
            case Stage.ToBus:
                if (!MarketRetail.IsWalkable(guest.Entrance.Bus, guest.Entrance.BusDoor))
                    return false;
                Enter(guest, guest.Entrance.Bus, guest.Entrance.BusDoor);
                return Move(guest, Stage.Leaving, guest.Entrance.BusStart);
            default:
                return false;
        }
    }

    private bool EnterRestaurant(Guest guest, Point door, int now)
    {
        Enter(guest, guest.Room, door);
        guest.Facing = 0;
        if (!FarmRestaurant.HasFood(guest.Room) || !(ReserveSeat(guest) || MoveToWaitingSpot(guest, now)))
            return Leave(guest);

        guest.Position += Vector2.UnitY * (Game1.tileSize / 2f);
        guest.Path.Push(door);
        return true;
    }

    private bool MoveToWaitingSpot(Guest guest, int now)
    {
        if (FarmShop.GetInsideDoor(guest.Room) is not Point door)
            return false;

        var taken = guests.Where(other => other != guest && other.Room == guest.Room && other.WaitingTile.HasValue)
            .Select(other => other.WaitingTile.GetValueOrDefault()).ToHashSet();
        var spots = WaitingSpots.Select(offset => door + offset).Where(tile => !taken.Contains(tile));
        if (MarketRetail.FindRoute(guest.Room, guest.Tile, spots, out Point spot) is not Stack<Point> path)
            return false;

        guest.Seat = null;
        guest.WaitingTile = spot;
        guest.Stage = Stage.Waiting;
        guest.WaitUntil = now + 20;
        guest.Path = path;
        guest.Destination = spot;
        return true;
    }

    private bool ReserveSeat(Guest guest)
    {
        if (FarmShop.GetInsideDoor(guest.Room) is not Point door)
            return false;

        foreach (Seat seat in FindSeats(guest.Room).OrderByDescending(seat => seat.Spaced)
            .ThenBy(seat => Vector2.DistanceSquared(seat.Tile.ToVector2(), guest.Tile.ToVector2())))
        {
            int occupied = seat.Chair.GetSittingFarmerCount();
            if (occupied >= seat.Chair.GetSeatCapacity()
                || guests.Any(other => other != guest && other.Seat?.Chair == seat.Chair && other.Seat.Tile == seat.Tile)
                || MarketRetail.FindRoute(guest.Room, guest.Tile, ApproachTiles(seat, door), out Point approach) is not Stack<Point> path)
                continue;
            guest.Seat = seat;
            guest.WaitingTile = null;
            guest.ChairApproach = approach;
            guest.Stage = Stage.ToChair;
            guest.Path = path;
            guest.Destination = approach;
            return true;
        }
        return false;
    }

    private bool Serve(Guest guest, int now)
    {
        string[] dishes = FarmRestaurant.MenuDishes(guest.Room).ToArray();
        for (int i = 0; i < dishes.Length; i++)
        {
            if (FarmRestaurant.TakeServing(guest.Room, dishes[(guest.MenuOffset + i) % dishes.Length]) is not Object food)
                continue;
            guest.Food = food;
            guest.Stage = Stage.Eating;
            guest.WaitUntil = now + MealMinutes;
            int price = MarketPrice.GetSalePrice(food);
            Game1.MasterPlayer.Money = (int)Math.Min(int.MaxValue, (long)Game1.MasterPlayer.Money + price);
            var sale = new MarketLedger.Sale(Game1.year, Game1.seasonIndex, Game1.dayOfMonth, guest.Buyer,
                food.QualifiedItemId, food.DisplayName, food.Quality, price, BuildingId: guest.Building.id.Value);
            ledger.RecordDiningSale(guest.Entrance.Farm, sale);
            return true;
        }
        return false;
    }

    private static bool SeatInPlace(GameLocation room, Seat seat) => room.furniture.Contains(seat.Chair)
        && (!seat.IsArmchair || seat.Chair.GetSittingDirection() == seat.Facing)
        && seat.Chair.GetSeatPositions(ignore_offsets: false).Contains(seat.TilePosition)
        && (seat.Table is null || room.GetFurnitureAt(seat.TilePosition + Steps[seat.Facing].ToVector2()) == seat.Table);

    private static IEnumerable<Seat> FindSeats(GameLocation room)
    {
        bool bar = FarmRestaurant.IsBar(room.ParentBuilding);
        foreach (Furniture chair in room.furniture.Where(piece => piece.GetSeatCapacity() > 0))
        {
            int facing = chair.GetSittingDirection();
            foreach (Vector2 tilePosition in chair.GetSeatPositions(ignore_offsets: false))
            {
                Vector2 near = tilePosition + Steps[facing].ToVector2();
                Furniture? table = room.GetFurnitureAt(near.ToPoint().ToVector2()) is Furniture found && found.IsTable() ? found : null;

                // A long table's visible top starts 44 pixels ABOVE its collision box.
                // Anchor both rows to that surface instead of the floor tile in front of the chair.
                if (table is not null && table.getTilesWide() >= 5 && table.getTilesHigh() == 2)
                {
                    Rectangle bounds = table.GetBoundingBox();
                    int x = (int)(tilePosition.X * Game1.tileSize) + Game1.tileSize / 2;
                    // Armchairs straddle two tiles. Check both outer edges, not the other half of the same seat.
                    int width = SeatWidth(chair, facing);
                    int offset = (width + 1) * Game1.tileSize / 2;
                    bool standard = facing is 0 or 2 && Math.Abs(x - bounds.Center.X) == offset;
                    bool spaced = standard && !HasAdjacentSeat(room, tilePosition.ToPoint(), facing, width);
                    // Drinks have no side utensils, so their centers can stay in line with the seats.
                    if (spaced && !bar)
                        x += Math.Sign(x - bounds.Center.X) * (width == 2 ? -16 : 12);
                    if (facing is 1 or 3)
                        x = facing == 1 ? bounds.Left + 32 : bounds.Right - 32;
                    bool backRow = facing == 2 || (facing is 1 or 3 && tilePosition.Y == table.TileLocation.Y);
                    int rowOffset = bar ? (backRow ? -20 : 32) : (backRow ? -16 : 36);
                    Vector2 center = new(x, bounds.Top + rowOffset);
                    int size = bar ? (spaced ? 48 : 32) : (spaced ? 64 : 48);
                    yield return new Seat(chair, table, tilePosition, facing, center, size, spaced);
                    continue;
                }

                // Preserve decorated or space-constrained starter tea tables. Keep both rows on the wood.
                if (bar && table?.QualifiedItemId == FarmRestaurant.TeaTableId && facing is 0 or 2)
                {
                    Rectangle bounds = table.GetBoundingBox();
                    float x = (tilePosition.X + 0.5f) * Game1.tileSize;
                    Vector2 center = new(x, bounds.Top + (facing == 2 ? 16 : 44));
                    yield return new Seat(chair, table, tilePosition, facing, center, 32, false);
                    continue;
                }

                // Keep compact layouts small.
                Vector2 plate = near * Game1.tileSize + (facing switch
                {
                    0 => new Vector2(32, table is null ? 40 : 54 - (table.getTilesHigh() - 1) * Game1.tileSize),
                    1 => new Vector2(14, 23),
                    2 => new Vector2(32, 16),
                    _ => new Vector2(50, 23)
                });
                yield return new Seat(chair, table, tilePosition, facing, plate, 32, false);
            }
        }
    }

    private static int SeatWidth(Furniture chair, int facing) =>
        chair.furniture_type.Value == Furniture.armchair && facing is 0 or 2 ? chair.getTilesWide() : 1;

    private static bool HasAdjacentSeat(GameLocation room, Point left, int facing, int width)
    {
        bool IsSeat(int x) => room.GetFurnitureAt(new Vector2(x, left.Y)) is Furniture neighbor
            && neighbor.GetSeatCapacity() > 0 && neighbor.GetSittingDirection() == facing;
        return IsSeat(left.X - 1) || IsSeat(left.X + width);
    }

    private static IEnumerable<Point> ApproachTiles(Seat seat, Point door)
    {
        // Either side or either half of the back can be the only open aisle.
        int width = SeatWidth(seat.Chair, seat.Facing);
        foreach (Point step in Steps)
        {
            if (step == Steps[seat.Facing])
                continue;
            Point tile = seat.Tile + step;
            if (step.X > 0)
                tile.X += width - 1;
            if (tile != door)
                yield return tile;
            if (width == 2 && step.X == 0 && tile + new Point(1, 0) != door)
                yield return tile + new Point(1, 0);
        }
    }

    private static bool Leave(Guest guest)
    {
        if (guest.Stage == Stage.Eating)
            guest.Position = guest.ChairApproach.ToVector2() * Game1.tileSize;
        guest.Seat = null;
        guest.WaitingTile = null;
        guest.Food = null;
        if (guest.Location == guest.Room)
            return FarmShop.GetInsideDoor(guest.Room) is Point door && Move(guest, Stage.ToExit, door);
        if (guest.Location == guest.Entrance.Farm)
            return Move(guest, Stage.ToBus, guest.Entrance.FarmDoor);
        return Move(guest, Stage.Leaving, guest.Entrance.BusStart);
    }

    private static void Enter(Guest guest, GameLocation location, Point tile)
    {
        guest.Location = location;
        guest.Position = tile.ToVector2() * Game1.tileSize;
    }

    private static bool Move(Guest guest, Stage stage, Point destination)
    {
        if (MarketRetail.FindRoute(guest.Location, guest.Tile, new[] { destination }, out _) is not Stack<Point> path)
            return false;
        guest.Stage = stage;
        guest.Path = path;
        guest.Destination = destination;
        return true;
    }

    private static int Direction(Vector2 delta) => Math.Abs(delta.X) > Math.Abs(delta.Y)
        ? (delta.X > 0 ? 1 : 3) : (delta.Y > 0 ? 2 : 0);

    private static bool WalkTowards(Guest guest, Vector2 target, float elapsed)
    {
        Vector2 delta = target - guest.Position;
        if (delta == Vector2.Zero)
            return true;

        guest.Facing = Direction(delta);
        guest.WalkTime += elapsed;
        float speed = WalkingSpeed * elapsed;
        if (delta.LengthSquared() > speed * speed)
        {
            guest.Position += Vector2.Normalize(delta) * speed;
            return false;
        }
        guest.Position = target;
        return true;
    }

    private static Farmer CreateModel(Outfit outfit)
    {
        var model = new Farmer();
        model.changeGender(outfit.Male);
        model.changeHairStyle(outfit.Hair);
        model.changeHairColor(outfit.HairColor);
        model.changeSkinColor(outfit.Skin);
        model.changeEyeColor(new Color(82, 62, 45));
        model.changeShirt(outfit.Shirt);
        model.changePantStyle(outfit.Pants);
        model.changePantsColor(outfit.PantsColor);
        model.changeShoeColor(outfit.Shoes);
        model.changeAccessory(outfit.Accessory);
        if (outfit.Hat >= 0)
            model.changeHat(outfit.Hat);
        model.UpdateClothing();
        return model;
    }

    private static void DrawGuests(GameLocation __instance, SpriteBatch b)
    {
        if (Game1.eventUp || instance.guests.Count == 0 || __instance.shouldHideCharacters())
            return;
        bool bar = FarmRestaurant.IsBar(__instance.ParentBuilding);
        foreach (Guest guest in instance.guests.Where(guest => guest.Location == __instance))
        {
            Farmer model = guest.Model;
            model.faceDirection(guest.Facing);
            model.Position = guest.Position;
            model.isSitting.Value = guest.Stage == Stage.Eating;
            float depth = (guest.Position.Y + 63) / 10000f;
            Vector2 position = Game1.GlobalToLocal(Game1.viewport, guest.Position - Vector2.UnitY * 64);
            Vector2 origin = Vector2.Zero;
            if (model.IsSitting() && guest.Seat is Seat occupied)
            {
                model.ShowSitting();
                position = model.getLocalPosition(Game1.viewport);
                // Leave room for hats between the near edge of a long table and the chair back.
                if (occupied.Facing == 0 && model.hat.Value is not null
                    && (occupied.Spaced || (bar && occupied.Table is not null)))
                    position.Y += 8;
                origin = new Vector2(model.xOffset, (model.yOffset + 128f - model.GetBoundingBox().Height / 2f) / 4f + 4f);
                depth = (occupied.PixelPosition.Y + 32) / 10000f;
            }
            else
            {
                int frame = guest.Facing switch { 0 => 12, 2 => 0, _ => 6 };
                if (guest.Path.Count > 0 || guest.Stage == Stage.ToDoor)
                    frame += WalkStride[(int)(guest.WalkTime / 0.12f) % WalkStride.Length];
                model.FarmerSprite.setCurrentSingleFrame(frame, 32000, flip: guest.Facing == 3);
            }
            model.FarmerRenderer.draw(b, model.FarmerSprite, model.FarmerSprite.SourceRect,
                position, origin, depth, Color.White, 0, model);
            if (guest.Seat is Seat seat && guest.Food is Object meal)
            {
                Vector2 plate = Game1.GlobalToLocal(Game1.viewport, seat.Plate);
                float plateDepth = ((seat.Table?.GetBoundingBox().Bottom ?? seat.Chair.GetBoundingBox().Bottom) + 1) / 10000f;
                if (bar && DrawDrink(b, meal, seat, plate, plateDepth))
                    continue;

                // Other mods' drinks keep their own icon; only restaurant dishes get cutlery.
                var data = ItemRegistry.GetDataOrErrorItem(meal.QualifiedItemId);
                Rectangle source = data.GetSourceRect();
                var plateOrigin = new Vector2(source.Width, source.Height) / 2f;
                float scale = seat.Size / (float)Math.Max(source.Width, source.Height);
                if (!bar && seat.Spaced && instance.placeSetting is Texture2D setting)
                {
                    b.Draw(setting, plate, null, Color.White, 0f, setting.Bounds.Center.ToVector2(), 4f,
                        seat.Facing == 2 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, plateDepth - 0.0001f);
                }
                // Match the tabletop perspective and keep 16px sprites on whole-pixel scales (4x by 3x).
                var mealScale = new Vector2(scale, !bar && seat.Spaced ? scale * 0.75f : scale);
                b.Draw(data.GetTexture(), plate, source, Color.White, 0f, plateOrigin, mealScale,
                    SpriteEffects.None, plateDepth);
            }
        }
    }

    private static bool DrawDrink(SpriteBatch b, Object drink, Seat seat, Vector2 center, float depth)
    {
        int frame = FarmRestaurant.DrinkFrame(drink.QualifiedItemId);
        if (frame < 0 || seat.Table is null || instance.barDrinks is not Texture2D atlas || atlas.Width < (frame + 1) * 18)
            return false;

        int scale = seat.Spaced ? 4 : seat.Table.getTilesWide() >= 5 && seat.Table.getTilesHigh() == 2 ? 3 : 2;
        b.Draw(atlas, center, new Rectangle(frame * 18, 0, 18, 12), Color.White, 0f,
            new Vector2(9, 6), scale, SpriteEffects.None, depth);
        return true;
    }

    private static IEnumerable<CodeInstruction> DrawOccupiedChair(IEnumerable<CodeInstruction> instructions)
    {
        var hasSittingFarmers = AccessTools.Method(typeof(Furniture), nameof(Furniture.HasSittingFarmers));
        var hasDiner = AccessTools.Method(typeof(RestaurantGuests), nameof(HasOccupantForDrawing));
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(hasSittingFarmers))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = hasDiner;
            }
            yield return instruction;
        }
    }

    private static bool HasOccupantForDrawing(Furniture chair) => chair.HasSittingFarmers()
        || (chair.furniture_type.Value is Furniture.chair or Furniture.armchair && IsOccupiedByDiner(chair));

    private static void CheckAssignedSeat(Furniture __instance, Farmer __0, ref Vector2? __result)
    {
        // Furniture chooses the seat inside AddSittingFarmer, after the player interacts.
        if (__result is Vector2 position && instance.guests.Any(guest => guest.Seat?.Chair == __instance
            && guest.Seat.TilePosition == position))
        {
            __instance.RemoveSittingFarmer(__0);
            __result = null;
        }
    }

    private static bool IsOccupiedByDiner(Furniture chair) => instance.guests.Count(guest =>
        guest.Stage == Stage.Eating && guest.Seat?.Chair == chair) >= chair.GetSeatCapacity() && chair.GetSeatCapacity() > 0;
}
