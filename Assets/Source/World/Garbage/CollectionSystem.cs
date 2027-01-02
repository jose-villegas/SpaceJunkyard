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
    [UpdateAfter(typeof(ParentSystem))]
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
                var settled = order.AtPocket;
                if (!SystemAPI.TryGetComponent<Orbitable>(point.ValueRO.Body, out var body) || !body.Available)
                {
                    continue;
                }
                ref var cargo = ref SystemAPI.GetComponentRW<ShipCargo>(ship).ValueRW;
                var reach = StationBerth.Reach(state.EntityManager, ship);
                TakeOrder(ref state, ship, ref order, ref request.ValueRW, cargo, fuel.ValueRO, flight.ValueRO,
                    clock.ElapsedTime);
                // Short of energy for both burns, a ship keeps its order and leaves once it has charged.
                if (order.Phase == CollectionPhase.Searching && energy.ValueRO.CanDepart)
                {
                    Depart(ref state, ship, ref order, ref flight.ValueRW, clock.ElapsedTime);
                }
                if (order.Target != Entity.Null && order.Phase != CollectionPhase.Searching)
                {
                    ServiceTarget(ref state, ref order, ref cargo, ref fuel.ValueRW, flight.ValueRO, orbit.ValueRO,
                        power, energy.ValueRO, reach, settled);
                }
                order.Berthed = StationBerth.Waiting(state.EntityManager, ship, reach);
            }
        }

        private void TakeOrder(ref SystemState state, Entity ship, ref Collector order, ref CollectRequest request,
            in ShipCargo cargo, in ShipFuel fuel, in OrbitTransfer flight, double now)
        {
            var grounded = SystemAPI.HasComponent<Grounded>(ship);
            if (grounded)
            {
                var habitat = order.Phase == CollectionPhase.Idle
                    ? StationBerth.At(state.EntityManager, ship, flight).Habitat
                    : Entity.Null;
                if (habitat != Entity.Null)
                {
                    // Already at the buyer: no trip or free-berth search is needed.
                    request = default;
                    if (cargo.Count > 0)
                    {
                        order.Begin(OrderAction.Sell, habitat);
                        order.Phase = CollectionPhase.FlyingToBuyer;
                    }
                    return;
                }
                request = new CollectRequest { Pending = true, Action = OrderAction.Sell };
            }
            // Only a loaded game has an idle ship in flight: the place it was bound for is gone since an update. Once
            // ignited, both burns are committed, so an order waits until it arrives.
            if (order.Phase == CollectionPhase.Idle && flight.Committed)
            {
                return;
            }
            var asked = request;
            request = default;
            var free = order.Takes(asked.Action, asked.Place);
            if (asked.Pending && free && (grounded ||
                    CollectRequest.Check(asked.Action, true, true, cargo, fuel, false, false) == OrderBlock.None))
            {
                Accept(ref state, ship, ref order, asked, now);
            }
        }

        private void ServiceTarget(ref SystemState state, ref Collector order, ref ShipCargo cargo, ref ShipFuel fuel,
            in OrbitTransfer flight, Orbiter orbit, PowerInterval power, in ShipEnergy energy, float reach, bool settled)
        {
            if (HandOver(ref state, ref order, ref fuel, reach))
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
                FollowOrder(ref state, ref order, ref cargo, flight, orbit, power, settled);
            }
            PauseService(ref order, paused);
        }

        // What is paid for goes in at once if the depot closes, also into a ship without power.
        private static bool HandOver(ref SystemState state, ref Collector order, ref ShipFuel fuel, float reach)
        {
            if (!order.VisitingDepot || order.Refill.Due <= 0 ||
                StationBerth.TryDepot(state.EntityManager, order.Target, reach, out _, out _))
            {
                return false;
            }
            fuel.Add(order.Refill.Due);
            order.Finish();
            return true;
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
            return _places.List(state.EntityManager, ship, action, now);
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

        // The ledger takes the money first. What is paid for then flows in.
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
                order.Refill.Pour(ref fuel, delta, depot);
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
            order.Refill = new FuelPurchase
            {
                Deal = SystemAPI.GetSingletonRW<Ledger>().ValueRW.Ask(), Station = station, Worked = delta
            };
            order.Phase = CollectionPhase.Refueling;
        }

        private Orbiter Pocket(ref SystemState state, Entity anchor)
        {
            var orbit = SystemAPI.GetComponent<Orbiter>(anchor);
            var patch = SystemAPI.GetComponent<GarbagePatch>(anchor);
            return patch.PocketOrbit(orbit);
        }

        private void FollowOrder(ref SystemState state, ref Collector order, ref ShipCargo cargo,
            OrbitTransfer flight, Orbiter ship, in PowerInterval power, bool settled)
        {
            if (flight.Remaining > 0)
            {
                order.Phase = flight.Coasting ? CollectionPhase.WaitingForBurn : CollectionPhase.Transferring;
                return;
            }
            if (!StationBerth.Online(state.EntityManager, order.Target, out _))
            {
                order.Finish();
                return;
            }
            if (!StationBerth.InFormation(ship, Pocket(ref state, order.Target)))
            {
                order.Phase = CollectionPhase.Searching;
                return;
            }
            var until = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime - power.Unavailable;
            // One that has just arrived starts with the next step.
            if (!settled || power.Stretches.IsEmpty)
            {
                Collect(ref state, ref order, ref cargo, until, 0);
                return;
            }
            // What settles during a blackout waits until the ship works again.
            for (var i = 0; i < power.Stretches.Length && order.Target != Entity.Null; i++)
            {
                Collect(ref state, ref order, ref cargo, until - power.After(i), power.Stretches[i].y);
            }
        }

        // Takes every cell that settled in time, each at its own moment, so the length of a step changes nothing. The ship
        // worked for this many seconds without a break, up to this moment.
        private void Collect(ref SystemState state, ref Collector order, ref ShipCargo cargo, double until, double worked)
        {
            var pieces = SystemAPI.GetBuffer<GarbageInstanceEntry>(order.Target);
            // Counted from that moment, so what lies before it is negative.
            var free = order.PickupIn - worked;
            var next = NextPickup(pieces, free, until);
            if (next <= 0 && !cargo.Full)
            {
                var commands = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged);
                while (next <= 0 && !cargo.Full)
                {
                    cargo.Count += Take(ref state, commands, pieces[0].Entity) ? 1 : 0;
                    pieces.RemoveAt(0);
                    free = next + order.SecondsPerPiece;
                    next = NextPickup(pieces, free, until);
                }
            }
            order.PickupIn = math.max(0, free);
            if (cargo.Full)
            {
                order.Finish();
                return;
            }
            // With nothing left in reach the ship waits here for more.
            order.Phase = !pieces.IsEmpty && pieces[0].ReadyAt <= until
                ? CollectionPhase.Collecting
                : CollectionPhase.WaitingForDebris;
        }

        // When the collector is free and the first cell has settled. Never if there is none.
        private static double NextPickup(DynamicBuffer<GarbageInstanceEntry> pieces, double free, double until)
        {
            return pieces.IsEmpty ? double.PositiveInfinity : math.max(free, pieces[0].ReadyAt - until);
        }

        // False if it is no cell any more.
        private bool Take(ref SystemState state, EntityCommandBuffer commands, Entity piece)
        {
            if (!SystemAPI.Exists(piece))
            {
                return false;
            }
            commands.DestroyEntity(piece);
            return SystemAPI.HasComponent<LocalTransform>(piece) && !SystemAPI.HasComponent<Disabled>(piece);
        }
    }
}
