using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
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
            state.RequireForUpdate<Ledger>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var clock = SystemAPI.GetSingleton<GameDynamics>();
            foreach (var (collector, request, flight, orbit, point, fuel, energy, ship) in SystemAPI.Query<RefRW<Collector>,
                         RefRW<CollectRequest>, RefRW<OrbitTransfer>, RefRO<Orbiter>, RefRO<OrbiterPoint>,
                         RefRW<ShipFuel>, RefRO<ShipEnergy>>().WithAll<ShipCargo, ShipWeight>().WithEntityAccess())
            {
                ref var order = ref collector.ValueRW;
                order.Berthed = false;
                var power = WorkInterval(ref order, ref request.ValueRW, energy.ValueRO, clock.DeltaTime);
                if (!SystemAPI.TryGetComponent<Orbitable>(point.ValueRO.Body, out var body) || !body.Available)
                {
                    continue;
                }
                ref var cargo = ref SystemAPI.GetComponentRW<ShipCargo>(ship).ValueRW;
                var reach = StationBerth.Reach(state.EntityManager, ship);
                var committed = flight.ValueRO.Remaining > 0 && !flight.ValueRO.AwaitsIgnition;
                if (SystemAPI.HasComponent<Grounded>(ship))
                {
                    var berthed = StationBerth.Waiting(state.EntityManager, ship, reach);
                    GoHome(ref order, ref request.ValueRW, !committed && !berthed);
                }
                // Short of energy for both burns, a ship keeps its order and leaves once it has charged.
                if (ShouldPlan(ref order, ref request.ValueRW, cargo, clock.ElapsedTime, committed) && energy.ValueRO.CanDepart)
                {
                    var craft = new CollectionRoute.Craft
                    {
                        Weight = SystemAPI.GetComponent<ShipWeight>(ship), Fuel = fuel.ValueRO, Cargo = cargo,
                        RatedBurnSeconds = order.BurnSeconds
                    };
                    FindIntercept(ref state, ship, ref order, ref flight.ValueRW, orbit.ValueRO, point.ValueRO.Body,
                        body.Mass, craft, clock.ElapsedTime, energy.ValueRO.OpenSeconds, reach);
                }
                ServiceTarget(ref state, ref order, ref cargo, ref fuel.ValueRW, flight.ValueRO, orbit.ValueRO,
                    power, energy.ValueRO, reach);
                order.Berthed = StationBerth.Waiting(state.EntityManager, ship, reach);
            }
        }

        private void ServiceTarget(ref SystemState state, ref Collector order, ref ShipCargo cargo, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter orbit, PowerInterval power, in ShipEnergy energy, float reach)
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
                    OfferCargo(ref state, ref order, cargo, orbit, reach);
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
                VisitDepot(ref state, ref order, ref fuel, flight, orbit, power.WorkSeconds, reach);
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

        // A ship that can no longer fly takes no orders. It still goes to a habitat, the only place that can refit it.
        private static void GoHome(ref Collector order, ref CollectRequest request, bool stray)
        {
            request = default;
            if (stray && order.Phase == CollectionPhase.Idle)
            {
                order.Selling = true;
                order.Phase = CollectionPhase.Searching;
            }
        }

        // Only a loaded game has an idle ship in flight: the place it was bound for is gone since an update. Once ignited, both
        // burns are committed, so an order waits until it arrives.
        private static bool ShouldPlan(ref Collector order, ref CollectRequest request, ShipCargo cargo, double now, bool committed)
        {
            if (order.Phase == CollectionPhase.Idle && committed)
            {
                return false;
            }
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

        private void FindIntercept(ref SystemState state, Entity self, ref Collector order, ref OrbitTransfer flight,
            Orbiter ship, Entity body, double mass, in CollectionRoute.Craft craft, double now, double preparation, float reach)
        {
            order.Phase = CollectionPhase.Searching;
            if (!SystemAPI.HasBuffer<OrbitalAreaBufferEntry>(body))
            {
                return;
            }
            var areas = SystemAPI.GetBufferLookup<OrbitalAreaBufferEntry>(true)[body];
            // Keep clear of the other ships if there is anywhere else to go. Otherwise rather share a place than wait forever.
            using var others = FindOthers(ref state, self);
            if (!TryRoute(ref state, others, ref order, ref flight, ship, areas, mass, craft, now, preparation, reach))
            {
                others.Clear();
                TryRoute(ref state, others, ref order, ref flight, ship, areas, mass, craft, now, preparation, reach);
            }
            if (order.Phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer)
            {
                // Retry offline stations without continually solving the same orbits.
                order.NextAction = now + 5;
            }
        }

        // False if the other ships leave no way. Then nothing has changed.
        private bool TryRoute(ref SystemState state, NativeList<OccupiedPlace> others, ref Collector order, ref OrbitTransfer flight,
            Orbiter ship, DynamicBuffer<OrbitalAreaBufferEntry> areas, double mass,
            in CollectionRoute.Craft craft, double now, double preparation, float reach)
        {
            using var docks = new NativeList<CollectionRoute.Dock>(Allocator.Temp);
            foreach (var area in areas)
            {
                if (TryDepot(ref state, area.Entity, reach, out var dock, out _) &&
                    OccupiedPlace.IsFree(others, area.Entity, false, dock.Orbit, reach))
                {
                    docks.Add(dock);
                }
            }
            var fixedOrder = order.Selling || order.ReturnPocket != Entity.Null;
            var route = new CollectionRoute(ship, mass, craft, docks, preparation, order.Selling, fixedOrder);
            FindDestinations(ref state, ref route, others, areas, order, now, reach);
            var planned = order;
            var path = flight;
            route.Assign(ref planned, ref path);
            if (planned.Target == Entity.Null && !others.IsEmpty)
            {
                return false;
            }
            order = planned;
            flight = path;
            return true;
        }

        private NativeList<OccupiedPlace> FindOthers(ref SystemState state, Entity self)
        {
            var places = new NativeList<OccupiedPlace>(4, Allocator.Temp);
            foreach (var (collector, orbit, transfer, other) in SystemAPI.Query<RefRO<Collector>, RefRO<Orbiter>,
                         RefRO<OrbitTransfer>>().WithEntityAccess())
            {
                if (other != self)
                {
                    OccupiedPlace.Add(ref places, collector.ValueRO, orbit.ValueRO, transfer.ValueRO,
                        StationBerth.Reach(state.EntityManager, other));
                }
            }
            return places;
        }

        private void FindDestinations(ref SystemState state, ref CollectionRoute route, NativeList<OccupiedPlace> others,
            DynamicBuffer<OrbitalAreaBufferEntry> areas, in Collector order, double now, float reach)
        {
            foreach (var area in areas)
            {
                var anchor = area.Entity;
                if (order.Selling)
                {
                    if (StationBerth.TryBuyer(state.EntityManager, anchor, reach, out var berth, out _) &&
                        OccupiedPlace.IsFree(others, anchor, false, berth, reach))
                    {
                        route.Consider(anchor, berth);
                    }
                    continue;
                }
                if (order.ReturnPocket == Entity.Null || anchor == order.ReturnPocket)
                {
                    ConsiderPocket(ref state, ref route, others, anchor, order, now, reach);
                }
            }
        }

        private void ConsiderPocket(ref SystemState state, ref CollectionRoute route, NativeList<OccupiedPlace> others,
            Entity anchor, in Collector order, double now, float reach)
        {
            if (!Available(ref state, anchor))
            {
                return;
            }
            var first = SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true)[anchor][0];
            var pocket = Pocket(ref state, anchor);
            if ((order.ReturnPocket == Entity.Null || first.ReadyAt <= order.PickupCutoff) &&
                OccupiedPlace.IsFree(others, anchor, true, pocket, reach))
            {
                route.Consider(anchor, pocket, first.ReadyAt - now);
            }
        }

        // The ledger pays. Until it does, the ship waits in the berth with its cells.
        private void OfferCargo(ref SystemState state, ref Collector order, in ShipCargo cargo, Orbiter ship, float reach)
        {
            if (order.Offer.Deal.Waiting)
            {
                return;
            }
            if (!StationBerth.TryBuyer(state.EntityManager, order.Target, reach, out var berth, out _) ||
                !StationBerth.InFormation(ship, berth))
            {
                order.Target = Entity.Null;
                order.Phase = CollectionPhase.Searching;
                return;
            }
            SystemAPI.TryGetComponent<StationId>(order.Target, out var station);
            order.Offer = new CargoOffer
            {
                Deal = SystemAPI.GetSingletonRW<Ledger>().ValueRW.Ask(), Cells = cargo.Count, Station = station
            };
        }

        private bool Available(ref SystemState state, Entity anchor)
        {
            return StationBerth.Online(state.EntityManager, anchor, out _) &&
                !SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true)[anchor].IsEmpty;
        }

        private bool TryDepot(ref SystemState state, Entity anchor, float reach, out CollectionRoute.Dock dock,
            out FuelDepot depot)
        {
            dock = new CollectionRoute.Dock { Anchor = anchor };
            return StationBerth.TryDepot(state.EntityManager, anchor, reach, out dock.Orbit, out depot);
        }

        private void VisitDepot(ref SystemState state, ref Collector order, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter ship, double delta, float reach)
        {
            if (flight.Remaining > 0)
            {
                return;
            }
            if (TryDepot(ref state, order.Target, reach, out var dock, out var depot) &&
                StationBerth.InFormation(ship, dock.Orbit))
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
            if (!Available(ref state, order.Target) ||
                !StationBerth.InFormation(ship, Pocket(ref state, order.Target)))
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
    }
}
