using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // A station of the flight, as far as the yard has to know it.
    internal readonly struct YardStation
    {
        internal readonly double Radius;
        // Around the planet, in degrees.
        internal readonly double Angle;
        internal readonly StationRoles Roles;

        internal YardStation(double radius, double angle, StationRoles roles)
        {
            Radius = radius;
            Angle = angle;
            Roles = roles;
        }
    }

    // Whether a new ship can do its work, by the rules the flight uses. WorldSubScene is not loaded in the
    // yard, so its stations are listed here. The launch test compares them with the real scene.
    internal static class FirstTrip
    {
        internal const double Mass = 59721.68;
        internal const double ParkingRadius = 26;
        internal const double DockDistance = 3.5;
        // The pocket trails its station by two fifths of five slots out of 72.
        internal const double PocketAngle = -math.PI_DBL / 18;

        private const StationRoles Habitat = StationRoles.Buys | StationRoles.Refits;

        // Nothing here counts on their number, their order or one height for all.
        internal static readonly YardStation[] Stations =
        {
            new(44, 0, StationRoles.None),
            new(44, 40, StationRoles.Refuels),
            new(44, 80, Habitat),
            new(44, 120, StationRoles.None),
            new(44, 160, StationRoles.Refuels),
            new(44, 200, Habitat),
            new(44, 240, StationRoles.None),
            new(44, 280, StationRoles.Refuels),
            new(44, 320, Habitat)
        };

        // Reach is the ship's, see ShipDesign. It decides how far from a station the ship berths. The player refuels it, so each
        // order has to work on its own from a full tank: the first pickup, and from any depot a sale or the next pickup.
        internal static bool CanFinish(in ShipSpecs specs, float reach = 0)
        {
            using var places = List(reach);
            // Which pocket comes first depends on when the player leaves, so every one of them has to work.
            if (Reachable(Visit(specs, new Orbiter(ParkingRadius), 0), OrderAction.Collect, places) < places.Length)
            {
                return false;
            }
            foreach (var place in places)
            {
                if ((place.Roles & StationRoles.Refuels) != 0 &&
                    (Reachable(Visit(specs, place.DepotBerth, specs.CargoCapacity), OrderAction.Sell, places) == 0 ||
                        Reachable(Visit(specs, place.DepotBerth, 0), OrderAction.Collect, places) == 0))
                {
                    return false;
                }
            }
            return true;
        }

        // The yard does not ask at which habitat the ship is, so it has to work from each that refits.
        internal static bool CanReachDepot(in ShipSpecs specs, ShipFuel fuel, int cells, float reach = 0)
        {
            using var places = List(reach);
            foreach (var place in places)
            {
                if ((place.Roles & StationRoles.Refits) == 0)
                {
                    continue;
                }
                var ship = Visit(specs, place.BuyerBerth, cells);
                ship.Craft.Fuel = fuel;
                if (Reachable(ship, OrderAction.Refuel, places) == 0)
                {
                    return false;
                }
            }
            return true;
        }

        internal static Orbiter Berth(int station, float reach = 0)
        {
            return Station(station).Offset(StationBerth.Dock(DockDistance, reach) / Stations[station].Radius);
        }

        internal static Orbiter Pocket(int station)
        {
            return Station(station).Offset(PocketAngle);
        }

        private static Orbiter Station(int index)
        {
            return new Orbiter(Stations[index].Radius, math.radians(Stations[index].Angle));
        }

        // With a full tank. It goes for a pocket empty, and sells a full hold, the heaviest it can be.
        private static Visitor Visit(in ShipSpecs specs, Orbiter from, int cells)
        {
            var ship = new Visitor
            {
                Mass = Mass, Orbit = from, Preparation = specs.PanelFoldSeconds,
                Craft = new Craft
                {
                    Weight = specs.Weight, Fuel = specs.Fuel, Cargo = specs.Cargo, RatedBurnSeconds = specs.BurnSeconds
                }
            };
            ship.Craft.Cargo.Count = cells;
            return ship;
        }

        // To how many places it can go.
        private static int Reachable(in Visitor ship, OrderAction action, in NativeArray<Place> places)
        {
            var offers = new NativeList<PlaceOffer>(places.Length, Allocator.Temp);
            PlaceList.Fill(ship, action, places, ref offers);
            var count = 0;
            foreach (var offer in offers)
            {
                count += offer.Block == PlaceBlock.None ? 1 : 0;
            }
            offers.Dispose();
            return count;
        }

        private static NativeArray<Place> List(float reach)
        {
            var places = new NativeArray<Place>(Stations.Length, Allocator.Temp);
            for (var i = 0; i < places.Length; i++)
            {
                places[i] = new Place
                {
                    // Only compared. Version 1 keeps station zero apart from Entity.Null.
                    Station = new Entity { Index = i, Version = 1 }, Open = true, Roles = Stations[i].Roles,
                    DepotBerth = Berth(i, reach), BuyerBerth = Berth(i, reach), Pocket = Pocket(i)
                };
            }
            return places;
        }
    }
}
