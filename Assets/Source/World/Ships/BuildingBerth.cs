using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // The empty berth of a station that builds ships. A new ship starts there.
    internal struct BuildingBerth
    {
        public StationId Station;
        public int Fee;
        public Orbiter Orbit;

        // The one closest to this ship, which may be waiting in a berth itself.
        internal static bool TryNearest(EntityManager manager, Entity ship, out BuildingBerth nearest)
        {
            nearest = default;
            var from = manager.GetComponentData<Orbiter>(ship);
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            var reach = StationBerth.Reach(manager, ship);
            var best = double.PositiveInfinity;
            using var ships = Occupied(manager);
            using var anchors = Anchors(manager);
            foreach (var anchor in anchors)
            {
                if (manager.GetComponentData<OrbiterPoint>(anchor).Body == body &&
                    TryOpen(manager, ships, anchor, reach, out var berth) && berth.Orbit.Distance(from) < best)
                {
                    best = berth.Orbit.Distance(from);
                    nearest = berth;
                }
            }
            return best < double.PositiveInfinity;
        }

        internal static bool TryFind(EntityManager manager, StationId station, float reach, out BuildingBerth berth)
        {
            using var ships = Occupied(manager);
            using var anchors = Anchors(manager);
            foreach (var anchor in anchors)
            {
                if (manager.GetComponentData<StationId>(anchor).Equals(station))
                {
                    return TryOpen(manager, ships, anchor, reach, out berth);
                }
            }
            berth = default;
            return false;
        }

        private static bool TryOpen(EntityManager manager, in NativeList<OccupiedPlace> ships, Entity anchor, float reach,
            out BuildingBerth berth)
        {
            berth = default;
            if (!StationBerth.TryBuyer(manager, anchor, reach, out var orbit, out _))
            {
                return false;
            }
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            if (!manager.HasComponent<ShipBuilder>(station) || !OccupiedPlace.IsFree(ships, anchor, false, orbit, reach))
            {
                return false;
            }
            berth.Station = manager.GetComponentData<StationId>(anchor);
            berth.Fee = manager.GetComponentData<ShipBuilder>(station).Fee;
            berth.Orbit = orbit;
            return true;
        }

        private static NativeArray<Entity> Anchors(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(StationId), typeof(GarbageSpawnControl), typeof(OrbiterPoint));
            return query.ToEntityArray(Allocator.Temp);
        }

        private static NativeList<OccupiedPlace> Occupied(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(Collector), typeof(Orbiter), typeof(OrbitTransfer));
            using var ships = query.ToEntityArray(Allocator.Temp);
            var places = new NativeList<OccupiedPlace>(math.max(1, 3 * ships.Length), Allocator.Temp);
            foreach (var ship in ships)
            {
                OccupiedPlace.Add(ref places, manager.GetComponentData<Collector>(ship), manager.GetComponentData<Orbiter>(ship),
                    manager.GetComponentData<OrbitTransfer>(ship), StationBerth.Reach(manager, ship));
            }
            return places;
        }
    }
}
