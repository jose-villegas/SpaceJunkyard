using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Saves
{
    // The least fuel that gets a ship to the end of its flight and on to a depot. Parts may have become heavier since it left.
    internal static class SafeFuel
    {
        // Expects a ship with its order, flight, cargo and weight in place. A grounded one goes by a habitat.
        internal static double Find(EntityManager manager, Entity ship, bool grounded)
        {
            var flight = manager.GetComponentData<OrbitTransfer>(ship);
            var cargo = manager.GetComponentData<ShipCargo>(ship);
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            var underWay = flight.Remaining > 0;
            var trip = new Trip
            {
                Weight = manager.GetComponentData<ShipWeight>(ship),
                Mass = manager.GetComponentData<AstronomicalBody>(body).Mass,
                Cells = cargo.Count
            };
            using var depots = new NativeList<Orbiter>(Allocator.Temp);
            using var habitats = new NativeList<Orbiter>(Allocator.Temp);
            var from = underWay ? flight.Arrival : manager.GetComponentData<Orbiter>(ship);
            var atPocket = FindBerths(manager, ship, from, underWay ? flight.UntilArrival : 0, trip.Mass, depots, habitats);
            // The planner allows for a hold that is filled there, even by a ship that has yet to be told to.
            if (atPocket && !grounded)
            {
                trip.Cells = math.max(cargo.Count, cargo.Capacity);
            }
            var left = grounded ? trip.Cheapest(from, habitats, depots) : trip.Cheapest(from, depots);
            return trip.Weight.Needed(flight.DeltaVWithin(flight.Remaining), cargo.Count, left);
        }

        // Where they are once the ship arrives. True if it is at a pocket then.
        private static bool FindBerths(EntityManager manager, Entity ship, Orbiter from, double later, double mass,
            NativeList<Orbiter> depots, NativeList<Orbiter> habitats)
        {
            var atPocket = false;
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            var reach = StationBerth.Reach(manager, ship);
            using var query = manager.CreateEntityQuery(typeof(GarbageSpawnControl), typeof(OrbiterPoint));
            using var anchors = query.ToEntityArray(Allocator.Temp);
            foreach (var anchor in anchors)
            {
                if (manager.GetComponentData<OrbiterPoint>(anchor).Body != body)
                {
                    continue;
                }
                var pocket = manager.GetComponentData<GarbagePatch>(anchor).PocketOrbit(manager.GetComponentData<Orbiter>(anchor));
                pocket.UpdateAngle(default, mass, later);
                atPocket |= StationBerth.InFormation(from, pocket);
                if (StationBerth.TryDepot(manager, anchor, reach, out var depot, out _))
                {
                    depot.UpdateAngle(default, mass, later);
                    depots.Add(depot);
                }
                if (StationBerth.TryBuyer(manager, anchor, reach, out var habitat, out _))
                {
                    habitat.UpdateAngle(default, mass, later);
                    habitats.Add(habitat);
                }
            }
            return atPocket;
        }

        private struct Trip
        {
            internal ShipWeight Weight;
            internal double Mass;
            internal int Cells;

            // To the best of these places, and from there to one of the next. Zero if there is none.
            internal readonly double Cheapest(Orbiter from, NativeList<Orbiter> places, NativeList<Orbiter> next = default)
            {
                var least = double.PositiveInfinity;
                foreach (var place in places)
                {
                    var left = next.IsCreated ? Cheapest(place, next) : 0;
                    var flight = OrbitTransfer.Plan(from, place, Mass);
                    least = math.min(least, Weight.Needed(flight.TotalDeltaV, Cells, left));
                }
                return math.isfinite(least) ? least : 0;
            }
        }
    }
}
