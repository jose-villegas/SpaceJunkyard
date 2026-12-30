using System;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Garbage
{
    // What a station does, in any mix. Its pocket is there either way.
    [Flags]
    internal enum StationRoles : byte
    {
        None,
        Refuels = 1,
        Buys = 2,
        Refits = 4
    }

    // Why a ship cannot be sent to a place.
    internal enum PlaceBlock : byte
    {
        None,
        Closed,
        // It circles another body, and no trip leads there yet.
        NoRoute,
        // The way there may be short enough, but no depot is left to go on to.
        NoDepot,
        // Enough after a refill.
        LowFuel,
        // Not even with a full tank from any depot.
        TooFar
    }

    // A station as the list needs it, whoever runs it and wherever it is.
    internal struct Place
    {
        public Entity Station;
        public Entity Body;
        public StationRoles Roles;
        public bool Open;
        // A station keeps ships that refuel and ships that sell at a distance of its own for each.
        public Orbiter DepotBerth;
        public Orbiter BuyerBerth;
        public Orbiter Pocket;
        public bool BerthTaken;
        public bool PocketTaken;
        // Seconds until the pocket has something to pick up. Infinite if nothing is on its way.
        public double PocketReadyIn;
        // In the pocket, ready to be picked up.
        public int Cells;
        // For each unit that ShipFuel counts. Free is a price too.
        public double FuelPrice;
        public long CellPrice;

        // Where a ship with this order waits. One that is just looking around goes to the pump, if there is one.
        internal readonly Orbiter Berth(OrderAction action)
        {
            return action is OrderAction.Sell or OrderAction.Refit || (Roles & StationRoles.Refuels) == 0 ? BuyerBerth : DepotBerth;
        }
    }

    // What a ship weighs and holds as it sets off.
    internal struct Craft
    {
        public ShipWeight Weight;
        public ShipFuel Fuel;
        public ShipCargo Cargo;
        public double RatedBurnSeconds;

        internal readonly double BurnSeconds => Weight.BurnSeconds(RatedBurnSeconds, Cargo.Count, Fuel.Remaining);

        // Fuel for a leg with what is aboard now.
        internal readonly double Needed(double deltaV, double left = 0)
        {
            return Weight.Needed(deltaV, Cargo.Count, left);
        }
    }

    // The ship that asks, as it would set off now.
    internal struct Visitor
    {
        public Entity Body;
        public double Mass;
        public Orbiter Orbit;
        public Craft Craft;
        public double Preparation;
        public double Trim;

        internal readonly OrbitTransfer Plan(Orbiter goal)
        {
            return OrbitTransfer.PlanWithTurn(Orbit, goal, Mass, Craft.BurnSeconds, Preparation, Trim);
        }
    }

    internal struct PlaceOffer
    {
        public Entity Station;
        public StationRoles Roles;
        public PlaceBlock Block;
        // What is against it on the side of the ship. The list of places cannot know, so whoever shows the offer adds it.
        public OrderBlock Order;
        // Another ship is there or on its way. It may still be chosen.
        public bool Taken;
        public OrbitTransfer Trip;
        public double Seconds;
        // What the trip burns.
        public double Fuel;
        // What the tank must hold for it: the trip and the way on to a depot. For Refuel the trip alone. Nothing if the ship is there.
        public double Needed;
        // For a tank that is full again after this trip.
        public long Price;
        // Of the fuel there, for each unit.
        public double FuelPrice;
        // For the cells aboard now.
        public long Income;
        public long CellPrice;
        public int Cells;
        public double PocketReadyIn;
    }

    // Where a ship can go. Knows only what it is given, so the flight, its buttons and the yard get the same answer.
    internal static class PlaceList
    {
        // One offer for each place that serves this order, in the order they came in. All of them for no order.
        internal static void Fill(in Visitor ship, OrderAction action, in NativeArray<Place> places,
            ref NativeList<PlaceOffer> offers)
        {
            offers.Clear();
            foreach (var place in places)
            {
                if (Serves(place.Roles, action))
                {
                    offers.Add(Offer(ship, action, place, places));
                }
            }
        }

        // What each station does and has, without a trip to any of them.
        internal static void Look(in NativeArray<Place> places, ref NativeList<PlaceOffer> offers)
        {
            offers.Clear();
            foreach (var place in places)
            {
                var offer = Known(place, place.Roles == StationRoles.None);
                offer.Block = place.Open ? PlaceBlock.None : PlaceBlock.Closed;
                offers.Add(offer);
            }
        }

        // The place of the offer that is reached first, one that no other ship holds if there is any. -1 without one.
        internal static int Soonest(in NativeArray<PlaceOffer> offers)
        {
            var best = -1;
            for (var i = 0; i < offers.Length; i++)
            {
                var offer = offers[i];
                if (offer.Block != PlaceBlock.None)
                {
                    continue;
                }
                if (best < 0 || (offer.Taken == offers[best].Taken ? IsSooner(offer, offers[best]) : offers[best].Taken))
                {
                    best = i;
                }
            }
            return best;
        }

        // While no pocket has anything on its way, all of them take forever, and the nearest is the one to wait at.
        private static bool IsSooner(in PlaceOffer offer, in PlaceOffer other)
        {
            return offer.Seconds == other.Seconds
                ? offer.Trip.Remaining < other.Trip.Remaining
                : offer.Seconds < other.Seconds;
        }

        // -1 if this station is not on the list.
        internal static int Find(in NativeArray<PlaceOffer> offers, Entity station)
        {
            for (var i = 0; i < offers.Length; i++)
            {
                if (offers[i].Station == station)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool Serves(StationRoles roles, OrderAction action)
        {
            return action switch
            {
                OrderAction.Refuel => (roles & StationRoles.Refuels) != 0,
                OrderAction.Sell => (roles & StationRoles.Buys) != 0,
                OrderAction.Refit => (roles & StationRoles.Refits) != 0,
                _ => true
            };
        }

        private static PlaceOffer Known(in Place place, bool pocket)
        {
            return new PlaceOffer
            {
                Station = place.Station, Roles = place.Roles, Taken = pocket ? place.PocketTaken : place.BerthTaken,
                FuelPrice = place.FuelPrice, CellPrice = place.CellPrice, Cells = place.Cells, PocketReadyIn = place.PocketReadyIn
            };
        }

        private static PlaceOffer Offer(in Visitor ship, OrderAction action, in Place place, in NativeArray<Place> places)
        {
            // A station without a role has no berth, only its pocket.
            var pocket = action == OrderAction.Collect || place.Roles == StationRoles.None;
            var offer = Known(place, pocket);
            if (place.Body != ship.Body)
            {
                offer.Block = PlaceBlock.NoRoute;
                return offer;
            }
            var craft = ship.Craft;
            var goal = pocket ? place.Pocket : place.Berth(action);
            offer.Trip = ship.Plan(goal);
            offer.Seconds = math.max(offer.Trip.Remaining, action == OrderAction.Collect ? place.PocketReadyIn : 0);
            offer.Fuel = craft.Weight.Spent(offer.Trip.TotalDeltaV, craft.Cargo.Count, craft.Fuel.Remaining);
            if ((place.Roles & StationRoles.Refuels) != 0)
            {
                var left = math.max(0, craft.Fuel.Remaining - offer.Fuel);
                offer.Price = FuelDepot.Bill(craft.Fuel.Capacity - left, place.FuelPrice);
            }
            if ((place.Roles & StationRoles.Buys) != 0)
            {
                offer.Income = craft.Cargo.Count * place.CellPrice;
            }
            // A pocket may fill the hold. Anywhere else the ship may have to leave as it came.
            var cells = action == OrderAction.Collect ? craft.Cargo.Capacity : craft.Cargo.Count;
            offer.Block = place.Open ? FuelBlock(ship, offer.Trip, goal, cells, places, out offer.Needed) : PlaceBlock.Closed;
            return offer;
        }

        private static PlaceBlock FuelBlock(in Visitor ship, in OrbitTransfer trip, Orbiter goal, int cells,
            in NativeArray<Place> places, out double needed)
        {
            needed = 0;
            if (trip.Remaining <= 0)
            {
                return PlaceBlock.None;
            }
            var craft = ship.Craft;
            var onward = WayOn(ship, goal, places);
            if (double.IsPositiveInfinity(onward))
            {
                needed = craft.Needed(trip.TotalDeltaV);
                return PlaceBlock.NoDepot;
            }
            var reserve = craft.Weight.Needed(onward, cells);
            needed = craft.Needed(trip.TotalDeltaV, reserve);
            if (craft.Fuel.CanSpend(needed))
            {
                return PlaceBlock.None;
            }
            var full = new ShipFuel(craft.Fuel.Capacity);
            foreach (var depot in places)
            {
                if (IsDepot(depot, ship.Body) && full.CanSpend(craft.Needed(
                        OrbitTransfer.Plan(depot.DepotBerth, goal, ship.Mass).TotalDeltaV, reserve)))
                {
                    return PlaceBlock.LowFuel;
                }
            }
            return PlaceBlock.TooFar;
        }

        // The least change of speed from here to a depot. On one ring the gaps never change. Between two the launch window does,
        // but not the cost. So the answer holds for as long as the stations do.
        private static double WayOn(in Visitor ship, Orbiter from, in NativeArray<Place> places)
        {
            var least = double.PositiveInfinity;
            foreach (var depot in places)
            {
                if (IsDepot(depot, ship.Body))
                {
                    least = math.min(least, OrbitTransfer.Plan(from, depot.DepotBerth, ship.Mass).TotalDeltaV);
                }
            }
            return least;
        }

        // Also one that another ship holds: it moves on, or they share.
        private static bool IsDepot(in Place place, Entity body)
        {
            return place.Open && place.Body == body && (place.Roles & StationRoles.Refuels) != 0;
        }
    }
}
