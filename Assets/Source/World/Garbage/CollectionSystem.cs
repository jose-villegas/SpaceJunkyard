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
        private PlaceSearch _places;

        public void OnCreate(ref SystemState state)
        {
            _places = new PlaceSearch(state.EntityManager);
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
                TakeOrder(ref state, ship, ref order, ref request.ValueRW, cargo, fuel.ValueRO, flight.ValueRO.Committed,
                    reach, clock.ElapsedTime);
                // Short of energy for both burns, a ship keeps its order and leaves once it has charged.
                if (order.Phase == CollectionPhase.Searching && energy.ValueRO.CanDepart)
                {
                    Depart(ref state, ship, ref order, ref flight.ValueRW, clock.ElapsedTime);
                }
                if (order.Target != Entity.Null && order.Phase != CollectionPhase.Searching)
                {
                    ServiceTarget(ref state, ref order, ref cargo, ref fuel.ValueRW, flight.ValueRO, orbit.ValueRO,
                        power, energy.ValueRO, reach);
                }
                order.Berthed = StationBerth.Waiting(state.EntityManager, ship, reach);
            }
        }

        private void TakeOrder(ref SystemState state, Entity ship, ref Collector order, ref CollectRequest request,
            in ShipCargo cargo, in ShipFuel fuel, bool committed, float reach, double now)
        {
            var grounded = SystemAPI.HasComponent<Grounded>(ship);
            if (grounded)
            {
                // It takes no orders. It still goes to a habitat, the only place that can refit it.
                request = StationBerth.Waiting(state.EntityManager, ship, reach)
                    ? default
                    : new CollectRequest { Pending = true, Action = OrderAction.Sell };
            }
            // Only a loaded game has an idle ship in flight: the place it was bound for is gone since an update. Once
            // ignited, both burns are committed, so an order waits until it arrives.
            if (order.Phase == CollectionPhase.Idle && committed)
            {
                return;
            }
            var asked = request;
            request = default;
            if (asked.Pending && order.Phase == CollectionPhase.Idle && (grounded ||
                    CollectRequest.Check(asked.Action, order.Phase, true, cargo, fuel, false, false) == OrderBlock.None))
            {
                Accept(ref state, ship, ref order, asked, now);
            }
        }

        private void ServiceTarget(ref SystemState state, ref Collector order, ref ShipCargo cargo, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter orbit, PowerInterval power, in ShipEnergy energy, float reach)
        {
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

        private void Accept(ref SystemState state, Entity ship, ref Collector order, in CollectRequest asked, double now)
        {
            using var offers = List(ref state, ship, asked.Action, now);
            var list = offers.AsArray();
            var found = asked.Place == Entity.Null ? PlaceList.Soonest(list) : PlaceList.Find(list, asked.Place);
            if (found >= 0 && list[found].Block == PlaceBlock.None)
            {
                order.Begin(asked.Action, list[found].Station);
            }
        }

        // The ship may have waited for energy, so its place is looked at again. An order that is no longer possible ends.
        private void Depart(ref SystemState state, Entity ship, ref Collector order, ref OrbitTransfer flight, double now)
        {
            using var offers = List(ref state, ship, order.Action, now);
            var list = offers.AsArray();
            var found = PlaceList.Find(list, order.Target);
            if (found < 0 || list[found].Block != PlaceBlock.None)
            {
                order.Finish();
                return;
            }
            flight = list[found].Trip;
            order.Phase = order.Action switch
            {
                OrderAction.Refuel => CollectionPhase.FlyingToDepot,
                OrderAction.Collect => CollectionPhase.WaitingForBurn,
                _ => CollectionPhase.FlyingToBuyer
            };
        }

        private NativeList<PlaceOffer> List(ref SystemState state, Entity ship, OrderAction action, double now)
        {
            return _places.List(state.EntityManager, ship, action, SystemAPI.GetSingleton<GameResources>().Cash, now);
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
                // To the same place, by the next window.
                order.Phase = CollectionPhase.Searching;
            }
            if (order.HasPickup)
            {
                // Freeze the pickup cadence without moving the cutoff for newly released cells.
                order.NextAction += delta - interval.WorkSeconds;
            }
            return interval;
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
                // Closed since it left, or it has to move up. Depart tells.
                order.Phase = CollectionPhase.Searching;
                return;
            }
            SystemAPI.TryGetComponent<StationId>(order.Target, out var station);
            order.Offer = new CargoOffer
            {
                Deal = SystemAPI.GetSingletonRW<Ledger>().ValueRW.Ask(), Cells = cargo.Count, Station = station
            };
        }

        // The ledger takes the money first. What is paid for then flows in, whatever happens to the station.
        private void VisitDepot(ref SystemState state, ref Collector order, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter ship, double delta, float reach)
        {
            if (flight.Remaining > 0 || order.Refill.Deal.Waiting)
            {
                return;
            }
            var open = StationBerth.TryDepot(state.EntityManager, order.Target, reach, out var berth, out var depot);
            if (order.Refill.Due > 0)
            {
                var amount = open ? math.min(order.Refill.Due, fuel.Capacity * delta / depot.FullTankSeconds) : order.Refill.Due;
                fuel.Add(amount);
                order.Refill.Due -= amount;
                order.Phase = CollectionPhase.Refueling;
                if (order.Refill.Due <= 0)
                {
                    order.Finish();
                }
                return;
            }
            if (!open || !StationBerth.InFormation(ship, berth))
            {
                order.Phase = CollectionPhase.Searching;
                return;
            }
            SystemAPI.TryGetComponent<StationId>(order.Target, out var station);
            order.Refill = new FuelPurchase { Deal = SystemAPI.GetSingletonRW<Ledger>().ValueRW.Ask(), Station = station };
            order.Phase = CollectionPhase.Refueling;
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
            if (!StationBerth.Online(state.EntityManager, order.Target, out _) ||
                !StationBerth.InFormation(ship, Pocket(ref state, order.Target)))
            {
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
                order.PickupCutoff = now - unavailable;
                if (!HasEligibleCell(pieces, order.PickupCutoff))
                {
                    order.Phase = CollectionPhase.WaitingForDebris;
                    return;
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
            if (cargo.Full || !HasEligibleCell(pieces, order.PickupCutoff))
            {
                order.Finish();
            }
        }
    }
}
