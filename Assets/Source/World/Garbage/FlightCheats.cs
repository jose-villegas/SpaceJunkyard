#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Garbage
{
    // Changes the flight by hand. The simulation carries on from there by its own rules.
    internal static class FlightCheats
    {
        // Batches owed to a pocket that is filled, for each cell it has room for. Batches vary in size.
        private const int Batches = 4;

        internal static void SetFuel(EntityManager manager, Entity ship, double share)
        {
            if (manager.HasComponent<ShipFuel>(ship))
            {
                var fuel = manager.GetComponentData<ShipFuel>(ship);
                fuel.Remaining = fuel.Capacity * math.saturate(share);
                manager.SetComponentData(ship, fuel);
                CheatMark.Set(manager);
            }
        }

        internal static void SetEnergy(EntityManager manager, Entity ship, double share)
        {
            if (manager.HasComponent<ShipEnergy>(ship))
            {
                var energy = manager.GetComponentData<ShipEnergy>(ship);
                // What is set aside for the second burn stays, as it does in the dark.
                energy.Remaining = math.max(energy.Kept, energy.Capacity * math.saturate(share));
                manager.SetComponentData(ship, energy);
                CheatMark.Set(manager);
            }
        }

        internal static void SetCargo(EntityManager manager, Entity ship, bool full)
        {
            if (manager.HasComponent<ShipCargo>(ship))
            {
                var cargo = manager.GetComponentData<ShipCargo>(ship);
                cargo.Count = full ? cargo.Capacity : 0;
                manager.SetComponentData(ship, cargo);
                CheatMark.Set(manager);
            }
        }

        // Makes batches overdue. The spawner releases them itself, up to the pocket's own limit.
        internal static void FillPockets(EntityManager manager, Entity ship, bool all)
        {
            using var clocks = manager.CreateEntityQuery(typeof(GameDynamics));
            using var query = manager.CreateEntityQuery(typeof(GarbagePatch), typeof(GarbageSpawnControl), typeof(LocalToWorld));
            using var pockets = query.ToEntityArray(Allocator.Temp);
            var now = clocks.GetSingleton<GameDynamics>().ElapsedTime;
            var nearest = all ? Entity.Null : Nearest(manager, ship, pockets);
            foreach (var pocket in pockets)
            {
                var control = manager.GetComponentData<GarbageSpawnControl>(pocket);
                if ((all || pocket == nearest) && control.Interval > 0)
                {
                    var limit = manager.GetComponentData<GarbagePatch>(pocket).SpawnConfiguration.SpawnLimit;
                    control.NextSpawnTime = now - Batches * limit * control.Interval;
                    manager.SetComponentData(pocket, control);
                    CheatMark.Set(manager);
                }
            }
        }

        // Straight into the first open berth that no other ship is in or bound for, with nothing left to do there but sell or
        // refit. Without one the ship stays where it is.
        internal static bool GoToBuyer(EntityManager manager, Entity ship)
        {
            if (!manager.HasComponent<Collector>(ship) || !manager.HasComponent<OrbiterPoint>(ship))
            {
                return false;
            }
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            if (!manager.HasBuffer<OrbitalAreaBufferEntry>(body))
            {
                return false;
            }
            using var areas = manager.GetBuffer<OrbitalAreaBufferEntry>(body, true).ToNativeArray(Allocator.Temp);
            using var others = FindOthers(manager, ship);
            var reach = StationBerth.Reach(manager, ship);
            foreach (var area in areas)
            {
                if (StationBerth.TryBuyer(manager, area.Entity, reach, out var berth, out _) &&
                    OccupiedPlace.IsFree(others, area.Entity, false, berth, reach))
                {
                    var order = manager.GetComponentData<Collector>(ship);
                    order.Finish();
                    // A deal that waits for its answer was made elsewhere.
                    order.Offer = default;
                    order.Refill = default;
                    order.LastSale.Buyer = area.Entity;
                    manager.SetComponentData(ship, order);
                    manager.SetComponentData(ship, berth);
                    manager.SetComponentData(ship, default(OrbitTransfer));
                    CancelBurn(manager, ship);
                    manager.SetComponentData(ship, default(CollectRequest));
                    CheatMark.Set(manager);
                    return true;
                }
            }
            return false;
        }

        // The trip ends here, so its second burn never comes and the next trip pays for both of its own.
        private static void CancelBurn(EntityManager manager, Entity ship)
        {
            if (manager.HasComponent<ShipEnergy>(ship))
            {
                var energy = manager.GetComponentData<ShipEnergy>(ship);
                energy.Kept = 0;
                manager.SetComponentData(ship, energy);
            }
        }

        private static NativeList<OccupiedPlace> FindOthers(EntityManager manager, Entity self)
        {
            var places = new NativeList<OccupiedPlace>(4, Allocator.Temp);
            using var query = manager.CreateEntityQuery(typeof(Collector), typeof(Orbiter), typeof(OrbitTransfer));
            using var ships = query.ToEntityArray(Allocator.Temp);
            foreach (var ship in ships)
            {
                if (ship != self)
                {
                    OccupiedPlace.AddNow(ref places, manager, ship);
                }
            }
            return places;
        }

        private static Entity Nearest(EntityManager manager, Entity ship, NativeArray<Entity> pockets)
        {
            var nearest = Entity.Null;
            if (!manager.HasComponent<LocalToWorld>(ship))
            {
                return nearest;
            }
            var from = manager.GetComponentData<LocalToWorld>(ship).Position;
            var least = float.MaxValue;
            foreach (var pocket in pockets)
            {
                var patch = manager.GetComponentData<GarbagePatch>(pocket);
                var distance = math.distance(from, math.transform(manager.GetComponentData<LocalToWorld>(pocket).Value, patch.PocketCenter));
                if (patch.IsActive && distance < least)
                {
                    (nearest, least) = (pocket, distance);
                }
            }
            return nearest;
        }
    }
}
#endif
