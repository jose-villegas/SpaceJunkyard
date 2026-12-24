using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.World.Ships
{
    // The empty berth of a station that builds ships. A new ship starts there.
    internal struct BuildingBerth
    {
        public StationId Station;
        public int Fee;
        public Orbiter Orbit;
    }

    // Finds one. It keeps its queries, as the price of the next ship is worked out again and again.
    internal readonly struct BerthSearch
    {
        private readonly EntityQuery _ships;
        private readonly EntityQuery _launches;
        private readonly EntityQuery _anchors;

        internal BerthSearch(EntityManager manager)
        {
            _ships = manager.CreateEntityQuery(typeof(Collector), typeof(Orbiter), typeof(OrbitTransfer));
            _launches = manager.CreateEntityQuery(typeof(ShipLaunch));
            _anchors = manager.CreateEntityQuery(typeof(StationId), typeof(GarbageSpawnControl), typeof(OrbiterPoint));
        }

        // The one closest to this ship, which may be waiting in a berth itself.
        internal bool TryNearest(EntityManager manager, Entity ship, out BuildingBerth nearest)
        {
            nearest = default;
            var from = manager.GetComponentData<Orbiter>(ship);
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            var reach = StationBerth.Reach(manager, ship);
            var best = double.PositiveInfinity;
            using var anchors = _anchors.ToEntityArray(Allocator.Temp);
            using var taken = FindTaken(manager, anchors, Entity.Null);
            foreach (var anchor in anchors)
            {
                if (TryOpen(manager, taken, anchor, body, reach, out var berth) && berth.Orbit.Distance(from) < best)
                {
                    best = berth.Orbit.Distance(from);
                    nearest = berth;
                }
            }
            return best < double.PositiveInfinity;
        }

        // The one at the station that this launch asked, around the body that ships are made for.
        internal bool TryFind(EntityManager manager, Entity request, Entity body, out BuildingBerth berth)
        {
            var station = manager.GetComponentData<ShipLaunch>(request).Station;
            using var anchors = _anchors.ToEntityArray(Allocator.Temp);
            using var taken = FindTaken(manager, anchors, request);
            foreach (var anchor in anchors)
            {
                if (manager.GetComponentData<StationId>(anchor).Equals(station))
                {
                    return TryOpen(manager, taken, anchor, body, StationBerth.Reach(manager, request), out berth);
                }
            }
            berth = default;
            return false;
        }

        private static bool TryOpen(EntityManager manager, in NativeList<OccupiedPlace> taken, Entity anchor, Entity body,
            float reach, out BuildingBerth berth)
        {
            berth = default;
            if (manager.GetComponentData<OrbiterPoint>(anchor).Body != body ||
                !StationBerth.TryBuyer(manager, anchor, reach, out var orbit, out _))
            {
                return false;
            }
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            if (!manager.HasComponent<ShipBuilder>(station) || !OccupiedPlace.IsFree(taken, anchor, false, orbit, reach))
            {
                return false;
            }
            berth.Station = manager.GetComponentData<StationId>(anchor);
            berth.Fee = manager.GetComponentData<ShipBuilder>(station).Fee;
            berth.Orbit = orbit;
            return true;
        }

        // Where ships are bound for, where they are now, as a new one appears at once, and where paid ones will appear.
        private NativeList<OccupiedPlace> FindTaken(EntityManager manager, in NativeArray<Entity> anchors, Entity self)
        {
            var places = new NativeList<OccupiedPlace>(4, Allocator.Temp);
            using var ships = _ships.ToEntityArray(Allocator.Temp);
            foreach (var ship in ships)
            {
                var orbit = manager.GetComponentData<Orbiter>(ship);
                var reach = StationBerth.Reach(manager, ship);
                OccupiedPlace.Add(ref places, manager.GetComponentData<Collector>(ship), orbit,
                    manager.GetComponentData<OrbitTransfer>(ship), reach);
                places.Add(OccupiedPlace.At(orbit, reach));
            }
            using var requests = _launches.ToEntityArray(Allocator.Temp);
            foreach (var request in requests)
            {
                var launch = manager.GetComponentData<ShipLaunch>(request);
                if (request == self || !launch.Due)
                {
                    continue;
                }
                foreach (var anchor in anchors)
                {
                    if (manager.GetComponentData<StationId>(anchor).Equals(launch.Station))
                    {
                        places.Add(OccupiedPlace.Berth(anchor));
                    }
                }
            }
            return places;
        }
    }
}
