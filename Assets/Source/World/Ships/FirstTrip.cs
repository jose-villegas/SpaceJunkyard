using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // Plans a new ship's first pickup and sale with the rules the flight uses. WorldSubScene is not loaded in the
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

        // Reach is the ship's, see ShipDesign. It decides how far from a station the ship berths.
        internal static bool CanFinish(in ShipSpecs specs, float reach = 0)
        {
            for (var i = 0; i < Stations; i++)
            {
                var ship = new Orbiter(ParkingRadius);
                var fuel = specs.Fuel;
                // Which pocket comes first depends on when the player leaves, so every one of them has to work.
                if (!Visit(specs, ref ship, ref fuel, i, Stations, false, reach) ||
                    !Visit(specs, ref ship, ref fuel, Buyer, Kinds, true, reach))
                {
                    return false;
                }
            }
            // Each leg kept enough fuel to reach a depot.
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

        private static bool Visit(in ShipSpecs specs, ref Orbiter ship, ref ShipFuel fuel, int first, int step,
            bool selling, float reach)
        {
            // It goes for the pocket empty and comes away with a full hold, the heaviest it can be.
            var craft = new CollectionRoute.Craft
            {
                Weight = specs.Weight, Cargo = specs.Cargo, RatedBurnSeconds = specs.BurnSeconds
            };
            craft.Cargo.Count = selling ? craft.Cargo.Capacity : 0;
            // One refill at each depot is the longest detour the planner can ask for.
            for (var stop = 0; stop <= Stations / Kinds; stop++)
            {
                var order = new Collector { Selling = selling };
                craft.Fuel = fuel;
                var flight = Plan(craft, ship, specs.PanelFoldSeconds, first, step, reach, ref order);
                if (order.Phase == CollectionPhase.NoFuelRoute)
                {
                    return false;
                }
                var target = order.Target.Index;
                if (!order.VisitingDepot)
                {
                    fuel.Remaining -= specs.Weight.Spent(flight.TotalDeltaV, craft.Cargo.Count, fuel.Remaining);
                    ship = selling ? Berth(target, reach) : Pocket(target);
                    return true;
                }
                fuel = specs.Fuel;
                ship = Berth(target, reach);
            }
            return false;
        }

        private static OrbitTransfer Plan(in CollectionRoute.Craft craft, Orbiter ship, double preparation, int first, int step,
            float reach, ref Collector order)
        {
            using var docks = new NativeList<CollectionRoute.Dock>(Stations, Allocator.Temp);
            for (var i = Depot; i < Stations; i += Kinds)
            {
                docks.Add(new CollectionRoute.Dock { Anchor = Anchor(i), Orbit = Berth(i, reach) });
            }
            var route = new CollectionRoute(ship, Mass, craft, docks, preparation, order.Selling, order.Selling);
            for (var i = first; i < Stations; i += step)
            {
                route.Consider(Anchor(i), order.Selling ? Berth(i, reach) : Pocket(i));
            }
            var flight = default(OrbitTransfer);
            route.Assign(ref order, ref flight);
            return flight;
        }

        // The planner only compares these. Version 1 keeps station zero apart from Entity.Null.
        private static Entity Anchor(int station)
        {
            return new Entity { Index = station, Version = 1 };
        }
    }
}
