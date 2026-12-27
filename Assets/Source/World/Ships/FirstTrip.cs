using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // Whether a new ship can do its work, by the rules the flight uses. WorldSubScene is not loaded in the
    // yard, so its low Earth orbits are repeated here. The launch test compares them with the real scene.
    internal static class FirstTrip
    {
        internal const double Mass = 59721.68;
        internal const double ParkingRadius = 26;
        internal const double RingRadius = 44;
        internal const int Stations = 9;
        internal const double DockDistance = 3.5;
        // The pocket trails its station by two fifths of five slots out of 72.
        internal const double PocketAngle = -math.PI_DBL / 18;

        // Stations repeat in this order around the ring.
        private const int Kinds = 3;
        private const int Depot = 1;
        private const int Buyer = 2;

        // Reach is the ship's, see ShipDesign. It decides how far from a station the ship berths. The player refuels it, so each
        // order has to work on its own from a full tank: the first pickup, and from any depot a sale or the next pickup.
        internal static bool CanFinish(in ShipSpecs specs, float reach = 0)
        {
            using var places = List(reach);
            // Which pocket comes first depends on when the player leaves, so every one of them has to work.
            if (Reachable(specs, new Orbiter(ParkingRadius), OrderAction.Collect, places) < places.Length)
            {
                return false;
            }
            foreach (var place in places)
            {
                if ((place.Roles & StationRoles.Refuels) != 0 &&
                    (Reachable(specs, place.Berth, OrderAction.Sell, places) == 0 ||
                        Reachable(specs, place.Berth, OrderAction.Collect, places) == 0))
                {
                    return false;
                }
            }
            return true;
        }

        // Every habitat has its depots at the same distances, so any of their berths will do.
        internal static bool CanReachDepot(in ShipSpecs specs, ShipFuel fuel, int cells, float reach = 0)
        {
            for (var i = Depot; i < Stations; i += Kinds)
            {
                var trip = OrbitTransfer.Plan(Berth(Buyer, reach), Berth(i, reach), Mass);
                if (fuel.CanSpend(specs.Weight.Needed(trip.TotalDeltaV, cells)))
                {
                    return true;
                }
            }
            return false;
        }

        // Stations share one orbit, so the angles between them never change and arrival times do not matter.
        internal static Orbiter Berth(int station, float reach = 0)
        {
            return Station(station).Offset(StationBerth.Dock(DockDistance, reach) / RingRadius);
        }

        internal static Orbiter Pocket(int station)
        {
            return Station(station).Offset(PocketAngle);
        }

        private static Orbiter Station(int index)
        {
            return new Orbiter(RingRadius, 2 * math.PI_DBL * index / Stations);
        }

        // To how many places a full tank takes it. It goes for a pocket empty, and sells a full hold, the heaviest it can be.
        private static int Reachable(in ShipSpecs specs, Orbiter from, OrderAction action, in NativeArray<Place> places)
        {
            var ship = new Visitor
            {
                Mass = Mass, Orbit = from, Preparation = specs.PanelFoldSeconds,
                Craft = new Craft
                {
                    Weight = specs.Weight, Fuel = specs.Fuel, Cargo = specs.Cargo, RatedBurnSeconds = specs.BurnSeconds
                }
            };
            ship.Craft.Cargo.Count = action == OrderAction.Sell ? specs.CargoCapacity : 0;
            var offers = new NativeList<PlaceOffer>(Stations, Allocator.Temp);
            PlaceList.Fill(ship, action, places, ref offers);
            var count = 0;
            foreach (var offer in offers)
            {
                count += offer.Block == PlaceBlock.None ? 1 : 0;
            }
            offers.Dispose();
            return count;
        }

        // The stations of the flight. All that the yard knows about where they are and what they do is in here.
        private static NativeArray<Place> List(float reach)
        {
            var places = new NativeArray<Place>(Stations, Allocator.Temp);
            for (var i = 0; i < Stations; i++)
            {
                places[i] = new Place
                {
                    // Only compared. Version 1 keeps station zero apart from Entity.Null.
                    Station = new Entity { Index = i, Version = 1 }, Open = true, Berth = Berth(i, reach), Pocket = Pocket(i),
                    Roles = (i % Kinds) switch
                    {
                        Depot => StationRoles.Refuels,
                        Buyer => StationRoles.Buys | StationRoles.Refits,
                        _ => StationRoles.None
                    }
                };
            }
            return places;
        }
    }
}
