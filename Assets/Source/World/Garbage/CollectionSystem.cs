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
            foreach (var (collector, request, flight, orbit, point, fuel, energy, ship) in SystemAPI.Query<RefRW<Collector>,
                         RefRW<CollectRequest>, RefRW<OrbitTransfer>, RefRO<Orbiter>, RefRO<OrbiterPoint>,
                         RefRW<ShipFuel>, RefRO<ShipEnergy>>().WithAll<ShipCargo>().WithEntityAccess())
            {
                ref var order = ref collector.ValueRW;
                order.Berthed = false;
                var power = WorkInterval(ref order, ref request.ValueRW, energy.ValueRO, clock.DeltaTime);
                if (!SystemAPI.TryGetComponent<Orbitable>(point.ValueRO.Body, out var body) || !body.Available)
                {
                    continue;
                }
                ref var cargo = ref SystemAPI.GetComponentRW<ShipCargo>(ship).ValueRW;
                if (ShouldPlan(ref order, ref request.ValueRW, cargo, clock.ElapsedTime) && energy.ValueRO.Powered)
                {
                    FindIntercept(ref state, ref order, ref flight.ValueRW, orbit.ValueRO, point.ValueRO.Body,
                        body.Mass, fuel.ValueRO, clock.ElapsedTime, energy.ValueRO.OpenSeconds);
                }
                ServiceTarget(ref state, ref order, ref cargo, ref fuel.ValueRW, flight.ValueRO, orbit.ValueRO,
                    power, energy.ValueRO);
                order.Berthed = InBerth(ref state, order, orbit.ValueRO);
            }
        }

        private bool InBerth(ref SystemState state, in Collector order, Orbiter ship)
        {
            return order.Phase == CollectionPhase.Idle && order.LastSale.Buyer != Entity.Null &&
                TryBuyer(ref state, order.LastSale.Buyer, out var berth, out _) && InFormation(ship, berth);
        }

        private void ServiceTarget(ref SystemState state, ref Collector order, ref ShipCargo cargo, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter orbit, PowerInterval power, in ShipEnergy energy)
        {
            if (order.Target == Entity.Null)
            {
                return;
            }
            // A long step can include stowed work followed by a blackout and a recovery coast.
            var arrived = flight.Remaining <= 0;
            var paused = arrived && (energy.OpenSeconds > 0 || energy.Recovering || !energy.Powered);
            var worked = power.StowOnArrival && power.WorkSeconds > 0;
            if (order.Phase == CollectionPhase.FlyingToBuyer)
            {
                if (arrived && (!paused || worked))
                {
                    SellCargo(ref state, ref order, ref cargo, orbit);
                }
                return;
            }
            if (!worked && (paused || !energy.Powered))
            {
                PauseService(ref order, paused);
                return;
            }
            if (order.VisitingDepot)
            {
                VisitDepot(ref state, ref order, ref fuel, flight, orbit, power.WorkSeconds);
            }
            else
            {
                FollowOrder(ref state, ref order, ref cargo, flight, orbit, power.Unavailable);
            }
            PauseService(ref order, paused);
        }

        private static void PauseService(ref Collector order, bool paused)
        {
            if (paused && order.Target != Entity.Null)
            {
                order.Phase = order.VisitingDepot ? CollectionPhase.PausedRefill :
                    order.HasPickup ? CollectionPhase.PausedPickup : CollectionPhase.WaitingForDebris;
            }
        }

        private static bool ShouldPlan(ref Collector order, ref CollectRequest request, ShipCargo cargo, double now)
        {
            var accepted = request.Pending && (!request.Sell || cargo.Count > 0);
            if (order.Phase == CollectionPhase.Idle && (accepted || cargo.Full))
            {
                order.Selling = cargo.Full || request.Sell;
                order.Phase = CollectionPhase.Searching;
            }
            request = default;
            return order.Phase == CollectionPhase.Searching ||
                (order.Phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer && now >= order.NextAction);
        }

        private static PowerInterval WorkInterval(ref Collector order, ref CollectRequest request,
            in ShipEnergy energy, double delta)
        {
            var interval = energy.Interval.Sampled ? energy.Interval : new PowerInterval(energy.Powered, delta);
            if (!interval.StartedPowered)
            {
                request = default;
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
            var fixedOrder = order.Selling || order.ReturnPocket != Entity.Null;
            var route = new CollectionRoute(ship, mass, order.BurnSeconds, fuel, docks, preparation, fixedOrder);
            FindDestinations(ref state, ref route, areas, order, now);
            route.Assign(ref order, ref flight);
            if (order.Phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer)
            {
                // Retry offline stations without continually solving the same orbits.
                order.NextAction = now + 5;
            }
        }

        private void FindDestinations(ref SystemState state, ref CollectionRoute route,
            DynamicBuffer<OrbitalAreaBufferEntry> areas, in Collector order, double now)
        {
            foreach (var area in areas)
            {
                var anchor = area.Entity;
                if (order.Selling)
                {
                    if (TryBuyer(ref state, anchor, out var berth, out _))
                    {
                        route.Consider(anchor, berth);
                    }
                    continue;
                }
                if (order.ReturnPocket != Entity.Null && anchor != order.ReturnPocket)
                {
                    continue;
                }
                if (Available(ref state, anchor))
                {
                    var first = SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true)[anchor][0];
                    if (order.ReturnPocket == Entity.Null || first.ReadyAt <= order.PickupCutoff)
                    {
                        route.Consider(anchor, Pocket(ref state, anchor), first.ReadyAt - now);
                    }
                }
            }
        }

        private bool TryBuyer(ref SystemState state, Entity anchor, out Orbiter berth, out CargoBuyer buyer)
        {
            buyer = default;
            berth = default;
            if (!Online(ref state, anchor, out var source) ||
                !SystemAPI.TryGetComponent(source.Station, out buyer) || buyer.Price <= 0)
            {
                return false;
            }
            berth = buyer.Berth(SystemAPI.GetComponent<Orbiter>(anchor));
            return true;
        }

        private void SellCargo(ref SystemState state, ref Collector order, ref ShipCargo cargo, Orbiter ship)
        {
            var anchor = order.Target;
            order.Target = Entity.Null;
            order.Phase = CollectionPhase.Searching;
            if (!TryBuyer(ref state, anchor, out var berth, out var buyer) || !InFormation(ship, berth))
            {
                return;
            }
            var paid = (long)cargo.Count * buyer.Price;
            SystemAPI.GetSingletonRW<GameResources>().ValueRW.Cash += paid;
            order.LastSale = new CargoSale
            {
                Number = order.LastSale.Number + 1, Cells = cargo.Count, Paid = paid, Buyer = anchor
            };
            cargo.Count = 0;
            order.Selling = false;
            if (order.ReturnPocket == Entity.Null)
            {
                order.Finish();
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

        private void FollowOrder(ref SystemState state, ref Collector order, ref ShipCargo cargo,
            OrbitTransfer flight, Orbiter ship, double unavailable)
        {
            if (flight.Remaining > 0)
            {
                order.Phase = flight.Coasting ? CollectionPhase.WaitingForBurn : CollectionPhase.Transferring;
                return;
            }
            if (!Available(ref state, order.Target) || !InFormation(ship, Pocket(ref state, order.Target)))
            {
                order.Target = Entity.Null;
                if (order.HasPickup)
                {
                    order.Finish();
                }
                else
                {
                    order.Phase = CollectionPhase.Searching;
                }
                return;
            }

            var pieces = SystemAPI.GetBuffer<GarbageInstanceEntry>(order.Target);
            var now = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;
            if (!order.HasPickup)
            {
                if (order.ReturnPocket == Entity.Null)
                {
                    order.PickupCutoff = now - unavailable;
                    if (!HasEligibleCell(pieces, order.PickupCutoff))
                    {
                        order.Phase = CollectionPhase.WaitingForDebris;
                        return;
                    }
                }
                order.NextAction = now;
            }
            order.Phase = CollectionPhase.Collecting;
            CollectSettled(ref state, ref order, ref cargo, pieces, now);
        }

        private static bool HasEligibleCell(DynamicBuffer<GarbageInstanceEntry> pieces, double cutoff)
        {
            // Another ship can take a cell from this ordered buffer while we wait for the next pickup.
            return !pieces.IsEmpty && pieces[0].ReadyAt <= cutoff;
        }

        private void CollectSettled(ref SystemState state, ref Collector order, ref ShipCargo cargo,
            DynamicBuffer<GarbageInstanceEntry> pieces, double now)
        {
            if (now < order.NextAction)
            {
                return;
            }

            var commands = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);
            while (!cargo.Full && now >= order.NextAction && HasEligibleCell(pieces, order.PickupCutoff))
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
                    cargo.Count++;
                }
            }
            var more = HasEligibleCell(pieces, order.PickupCutoff);
            if (cargo.Full)
            {
                order.ReturnPocket = more ? order.Target : Entity.Null;
                order.Selling = true;
                order.Target = Entity.Null;
                order.Phase = CollectionPhase.Searching;
            }
            else if (!more)
            {
                order.Finish();
            }
        }

        private static bool InFormation(Orbiter ship, Orbiter pocket)
        {
            return math.abs(ship.Radius - pocket.Radius) < 1e-5 &&
                math.cos(ship.CurrentAngle - pocket.CurrentAngle) > 1 - 1e-8;
        }
    }
}
