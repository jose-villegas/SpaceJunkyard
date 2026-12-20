using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Garbage
{
    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(OrbitingSystem))]
    [UpdateBefore(typeof(LocalToWorldSystem))]
    public partial struct CollectionSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Collector>();
            state.RequireForUpdate<GameResources>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<GameDynamics>();
            foreach (var (collector, request, flight, orbit, point, fuel, energy) in SystemAPI.Query<RefRW<Collector>,
                         RefRW<CollectRequest>, RefRW<OrbitTransfer>, RefRO<Orbiter>, RefRO<OrbiterPoint>,
                         RefRW<ShipFuel>, RefRO<ShipEnergy>>())
            {
                ref var order = ref collector.ValueRW;
                var power = WorkInterval(ref order, ref request.ValueRW, energy.ValueRO, clock.DeltaTime);
                if (!SystemAPI.TryGetComponent<Orbitable>(point.ValueRO.Body, out var body) || !body.Available)
                {
                    continue;
                }
                if (ShouldPlan(ref order, ref request.ValueRW, clock.ElapsedTime) && energy.ValueRO.Powered)
                {
                    FindIntercept(ref state, ref order, ref flight.ValueRW, orbit.ValueRO, point.ValueRO.Body,
                        body.Mass, fuel.ValueRO, clock.ElapsedTime, energy.ValueRO.OpenSeconds);
                }
                ServiceTarget(ref state, ref order, ref fuel.ValueRW, flight.ValueRO, orbit.ValueRO, power, energy.ValueRO);
            }
        }

        private void ServiceTarget(ref SystemState state, ref Collector order, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter orbit, PowerInterval power, in ShipEnergy energy)
        {
            if (order.Target == Entity.Null)
            {
                return;
            }
            // A long step can include stowed work followed by a blackout and a recovery coast.
            var paused = flight.Remaining <= 0 && (energy.OpenSeconds > 0 || energy.Recovering || !energy.Powered);
            var worked = power.StowOnArrival && power.WorkSeconds > 0;
            if (worked || (!paused && energy.Powered))
            {
                if (order.VisitingDepot)
                {
                    VisitDepot(ref state, ref order, ref fuel, flight, orbit, power.WorkSeconds);
                }
                else
                {
                    FollowOrder(ref state, ref order, flight, orbit, power.Unavailable);
                }
            }
            if (paused && order.Target != Entity.Null)
            {
                order.Phase = order.VisitingDepot ? CollectionPhase.PausedRefill :
                    order.HasPickup ? CollectionPhase.PausedPickup : CollectionPhase.WaitingForDebris;
            }
        }

        private static bool ShouldPlan(ref Collector order, ref CollectRequest request, double now)
        {
            if (request.Pending && order.Phase == CollectionPhase.Idle)
            {
                order.Phase = CollectionPhase.Searching;
            }
            request.Pending = false;
            return order.Phase == CollectionPhase.Searching ||
                (order.Phase == CollectionPhase.NoFuelRoute && now >= order.NextAction);
        }

        private static PowerInterval WorkInterval(ref Collector order, ref CollectRequest request,
            in ShipEnergy energy, double delta)
        {
            var interval = energy.Interval.Sampled ? energy.Interval : new PowerInterval(energy.Powered, delta);
            if (!interval.StartedPowered)
            {
                request.Pending = false;
            }
            if (interval.MissedLaunch)
            {
                order.Target = Entity.Null;
                order.Phase = CollectionPhase.Searching;
            }
            if (order.HasPickup)
            {
                // Freeze the pickup cadence without moving the cutoff for newly released cells.
                order.NextAction += delta - interval.WorkSeconds;
            }
            return interval;
        }

        private void FindIntercept(ref SystemState state, ref Collector order, ref OrbitTransfer flight,
            Orbiter ship, Entity body, double mass, ShipFuel fuel, double now, double preparation)
        {
            order.Phase = CollectionPhase.Searching;
            if (!SystemAPI.HasBuffer<OrbitalAreaBufferEntry>(body))
            {
                return;
            }
            var areas = SystemAPI.GetBufferLookup<OrbitalAreaBufferEntry>(true)[body];
            using var docks = new NativeList<CollectionRoute.Dock>(Allocator.Temp);
            foreach (var area in areas)
            {
                if (TryDepot(ref state, area.Entity, out var dock, out _))
                {
                    docks.Add(dock);
                }
            }
            var route = new CollectionRoute(ship, mass, order.BurnSeconds, fuel, docks, preparation);
            foreach (var area in areas)
            {
                if (!Available(ref state, area.Entity))
                {
                    continue;
                }
                var first = SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true)[area.Entity][0];
                route.Consider(area.Entity, Pocket(ref state, area.Entity), first.ReadyAt - now);
            }
            route.Assign(ref order, ref flight);
            if (order.Phase == CollectionPhase.NoFuelRoute)
            {
                // Retry a temporarily offline depot without continually solving the same orbits.
                order.NextAction = now + 5;
            }
        }

        private bool Online(ref SystemState state, Entity anchor, out GarbageSpawnControl source)
        {
            return SystemAPI.TryGetComponent<GarbageSpawnControl>(anchor, out source) &&
                !SystemAPI.HasComponent<Disabled>(anchor) &&
                SystemAPI.HasComponent<LocalTransform>(source.Station) && !SystemAPI.HasComponent<Disabled>(source.Station) &&
                SystemAPI.HasComponent<Orbiter>(anchor) &&
                SystemAPI.TryGetComponent<GarbagePatch>(anchor, out var patch) && patch.IsActive;
        }

        private bool Available(ref SystemState state, Entity anchor)
        {
            return Online(ref state, anchor, out _) &&
                !SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true)[anchor].IsEmpty;
        }

        private bool TryDepot(ref SystemState state, Entity anchor, out CollectionRoute.Dock dock, out FuelDepot depot)
        {
            dock = default;
            depot = default;
            if (!Online(ref state, anchor, out var source) ||
                !SystemAPI.TryGetComponent<FuelDepot>(source.Station, out depot) || depot.FullTankSeconds <= 0)
            {
                return false;
            }
            dock.Anchor = anchor;
            dock.Orbit = depot.Berth(SystemAPI.GetComponent<Orbiter>(anchor));
            return true;
        }

        private void VisitDepot(ref SystemState state, ref Collector order, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter ship, double delta)
        {
            if (flight.Remaining > 0)
            {
                return;
            }
            if (TryDepot(ref state, order.Target, out var dock, out var depot) && InFormation(ship, dock.Orbit))
            {
                fuel.Refill(delta, depot.FullTankSeconds);
                if (fuel.Remaining < fuel.Capacity)
                {
                    order.Phase = CollectionPhase.Refueling;
                    return;
                }
            }
            order.Target = Entity.Null;
            order.Phase = CollectionPhase.Searching;
        }

        private Orbiter Pocket(ref SystemState state, Entity anchor)
        {
            var orbit = SystemAPI.GetComponent<Orbiter>(anchor);
            var patch = SystemAPI.GetComponent<GarbagePatch>(anchor);
            return patch.PocketOrbit(orbit);
        }

        private void FollowOrder(ref SystemState state, ref Collector order, OrbitTransfer flight, Orbiter ship,
            double unavailable)
        {
            if (flight.Remaining > 0)
            {
                order.Phase = flight.Coasting ? CollectionPhase.WaitingForBurn : CollectionPhase.Transferring;
                return;
            }
            if (!Available(ref state, order.Target) || !InFormation(ship, Pocket(ref state, order.Target)))
            {
                order.Target = Entity.Null;
                order.Phase = order.HasPickup ? CollectionPhase.Idle : CollectionPhase.Searching;
                return;
            }

            var pieces = SystemAPI.GetBuffer<GarbageInstanceEntry>(order.Target);
            var now = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;
            if (!order.HasPickup)
            {
                var cutoff = now - unavailable;
                if (pieces[0].ReadyAt > cutoff)
                {
                    order.Phase = CollectionPhase.WaitingForDebris;
                    return;
                }
                order.PickupCutoff = cutoff;
                order.NextAction = now;
            }
            order.Phase = CollectionPhase.Collecting;
            CollectSettled(ref state, ref order, pieces, now);
        }

        private static bool HasEligibleCell(DynamicBuffer<GarbageInstanceEntry> pieces, double cutoff)
        {
            // Another ship can take a cell from this ordered buffer while we wait for the next pickup.
            return !pieces.IsEmpty && pieces[0].ReadyAt <= cutoff;
        }

        private void CollectSettled(ref SystemState state, ref Collector order,
            DynamicBuffer<GarbageInstanceEntry> pieces, double now)
        {
            if (now < order.NextAction)
            {
                return;
            }

            var commands = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);
            var resources = SystemAPI.GetSingletonRW<GameResources>();
            while (now >= order.NextAction && HasEligibleCell(pieces, order.PickupCutoff))
            {
                var piece = pieces[0].Entity;
                pieces.RemoveAt(0);
                order.NextAction += order.SecondsPerPiece;
                if (!SystemAPI.Exists(piece))
                {
                    continue;
                }
                commands.DestroyEntity(piece);
                if (SystemAPI.HasComponent<LocalTransform>(piece) && !SystemAPI.HasComponent<Disabled>(piece))
                {
                    resources.ValueRW.Cash += order.Price;
                }
            }
            if (!HasEligibleCell(pieces, order.PickupCutoff))
            {
                order.Phase = CollectionPhase.Idle;
                order.Target = Entity.Null;
            }
        }

        private static bool InFormation(Orbiter ship, Orbiter pocket)
        {
            return math.abs(ship.Radius - pocket.Radius) < 1e-5 &&
                math.cos(ship.CurrentAngle - pocket.CurrentAngle) > 1 - 1e-8;
        }
    }
}
