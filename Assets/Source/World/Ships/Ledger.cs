using System;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.World.Ships
{
    // The numbers of both are in player saves: add new ones at the end.
    internal enum DealState : byte
    {
        None,
        Asked,
        Accepted,
        Refused
    }

    internal enum Refusal : byte
    {
        None,
        Money,
        FleetFull,
        NoYard,
        NotDocked,
        Unfit,
        Forgotten,
        Price
    }

    // One change to the money or to what the player owns. Its number stays the same from the request to the answer, so asking
    // again never pays again. Whoever asks has to wait: the answer usually comes within the same step, but need not.
    internal struct Deal
    {
        public long Id;
        public DealState State;
        public Refusal Reason;
        // Answered from memory. Everything it asked for has been done already.
        public bool Repeated;

        internal readonly bool Waiting => State == DealState.Asked;
        internal readonly bool Accepted => State == DealState.Accepted;
        internal readonly bool Refused => State == DealState.Refused;
    }

    // The numbers given out so far. Deals never share one, ships and designs only within a game.
    internal struct Ledger : IComponentData
    {
        // Tells one game from another. Drawn when a game begins, zero before.
        public long Game;
        // A cheat changed this game, for good.
        public bool Cheated;
        // The player's save that this game was last saved to or loaded from. Zero without one.
        public int OwnSave;
        public long LastDeal;
        public int LastShip;
        public int LastDesign;
        // The part of the cash that a cheat has lent. It goes on from one game to the next, and into no save.
        public long Lent;

        internal static long DrawGame()
        {
            // Never zero, as part of it is always set.
            return BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) | 1;
        }

        internal Deal Ask()
        {
            return new Deal { Id = ++LastDeal, State = DealState.Asked };
        }

        internal static Deal Ask(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(Ledger));
            return query.GetSingletonRW<Ledger>().ValueRW.Ask();
        }
    }

    // Recent answers, oldest first.
    [InternalBufferCapacity(0)]
    internal struct SettledDeal : IBufferElementData
    {
        public Deal Value;
    }

    // Answers every request for a ship, a refit or a payment. Nothing else changes the player's cash.
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(GameInitializer))]
    internal partial struct LedgerSystem : ISystem
    {
        internal const int Remembered = 32;
        private EntityQuery _launches;
        private EntityQuery _refits;
        private EntityQuery _ships;
        private BerthSearch _berths;

        public void OnCreate(ref SystemState state)
        {
            _launches = SystemAPI.QueryBuilder().WithAll<ShipLaunch>().Build();
            _refits = SystemAPI.QueryBuilder().WithAll<ShipRefit>().Build();
            _ships = SystemAPI.QueryBuilder().WithAll<ShipNumber>().WithOptions(EntityQueryOptions.IncludeDisabledEntities).Build();
            _berths = new BerthSearch(state.EntityManager);
            FindCredits(ref state);
            state.RequireForUpdate<Ledger>();
            state.RequireForUpdate<GameResources>();
        }

        public void OnUpdate(ref SystemState state)
        {
            SettleLaunches(ref state);
            SettleRefits(ref state);
            SettleCargo(ref state);
            SettleFuel(ref state);
            SettleCredits(ref state);
        }

        private void SettleLaunches(ref SystemState state)
        {
            if (_launches.IsEmpty)
            {
                return;
            }
            using var requests = _launches.ToEntityArray(Allocator.Temp);
            foreach (var request in requests)
            {
                var launch = state.EntityManager.GetComponentData<ShipLaunch>(request);
                if (!launch.Deal.Waiting)
                {
                    continue;
                }
                if (!Recall(ref state, ref launch.Deal))
                {
                    Close(ref state, ref launch.Deal, Pay(ref state, launch, request));
                }
                state.EntityManager.SetComponentData(request, launch);
            }
        }

        private Refusal Pay(ref SystemState state, in ShipLaunch launch, Entity request)
        {
            if (!launch.Specs.Flightworthy)
            {
                return Refusal.Unfit;
            }
            var price = launch.Specs.Price;
            if (!launch.NewGame)
            {
                if (!SystemAPI.TryGetSingleton<ShipSlip>(out var slip) || Fleet(ref state) >= slip.MostShips)
                {
                    return Refusal.FleetFull;
                }
                if (!_berths.TryFind(state.EntityManager, request, slip.Body, out var berth))
                {
                    return Refusal.NoYard;
                }
                price += berth.Fee;
            }
            // The balance and speed may be left over from an earlier game.
            var budget = new YardBudget(launch.NewGame ? launch.Funds : SystemAPI.GetSingleton<GameResources>().Cash);
            if (budget.Over(price) > 0)
            {
                return Refusal.Money;
            }
            // The fee may have changed since the player said yes.
            if (!launch.NewGame && price != launch.Agreed)
            {
                return Refusal.Price;
            }
            if (launch.NewGame)
            {
                ref var ledger = ref SystemAPI.GetSingletonRW<Ledger>().ValueRW;
                ledger.LastShip = ledger.LastDesign = ledger.OwnSave = 0;
                ledger.Game = Ledger.DrawGame();
                ledger.Cheated = ledger.Lent != 0;
                ref var clock = ref SystemAPI.GetSingletonRW<GameDynamics>().ValueRW;
                clock.RequestedSpeed = GameDynamics.Speeds[0];
                clock.Paused = false;
            }
            SystemAPI.GetSingletonRW<GameResources>().ValueRW.Cash = budget.Left(price);
            NumberDesign(ref state, request);
            return Refusal.None;
        }

        // Ships that are paid for count, even before the scene can show them.
        private int Fleet(ref SystemState state)
        {
            var count = _ships.CalculateEntityCount();
            using var launches = _launches.ToComponentDataArray<ShipLaunch>(Allocator.Temp);
            foreach (var launch in launches)
            {
                count += launch.Due ? 1 : 0;
            }
            return count;
        }

        private void SettleRefits(ref SystemState state)
        {
            if (_refits.IsEmpty)
            {
                return;
            }
            using var requests = _refits.ToEntityArray(Allocator.Temp);
            foreach (var request in requests)
            {
                var refit = state.EntityManager.GetComponentData<ShipRefit>(request);
                if (!refit.Deal.Waiting)
                {
                    continue;
                }
                var known = Recall(ref state, ref refit.Deal);
                if (!known)
                {
                    Close(ref state, ref refit.Deal, Pay(ref state, refit, request));
                }
                state.EntityManager.SetComponentData(request, refit);
                if (!known && refit.Accepted)
                {
                    refit.Fit(state.EntityManager, request);
                }
            }
        }

        // The yard checks the same things, but this decides.
        private Refusal Pay(ref SystemState state, in ShipRefit refit, Entity request)
        {
            var manager = state.EntityManager;
            if (!SystemAPI.TryGetSingleton<RefitBay>(out var bay) || bay.Paid || bay.Ship != refit.Ship ||
                !RefitBay.Admits(manager, refit.Ship))
            {
                return Refusal.NotDocked;
            }
            if (!refit.CanFly(manager, request))
            {
                return Refusal.Unfit;
            }
            var budget = new YardBudget(SystemAPI.GetSingleton<GameResources>().Cash,
                manager.GetComponentData<ShipDesign>(refit.Ship).Price);
            if (budget.Over(refit.Specs.Price) > 0)
            {
                return Refusal.Money;
            }
            SystemAPI.GetSingletonRW<GameResources>().ValueRW.Cash = budget.Left(refit.Specs.Price);
            SystemAPI.GetSingletonRW<RefitBay>().ValueRW.Paid = true;
            NumberDesign(ref state, request);
            return Refusal.None;
        }

        // Ships that share a design share its number. A copy brings the number along.
        private void NumberDesign(ref SystemState state, Entity request)
        {
            if (!SystemAPI.HasComponent<ShipDesign>(request))
            {
                return;
            }
            var design = SystemAPI.GetComponent<ShipDesign>(request);
            if (design.Number == 0)
            {
                design.Number = ++SystemAPI.GetSingletonRW<Ledger>().ValueRW.LastDesign;
                SystemAPI.SetComponent(request, design);
            }
        }

        private void SettleCargo(ref SystemState state)
        {
            using var sellers = new NativeList<Entity>(Allocator.Temp);
            foreach (var (order, ship) in SystemAPI.Query<RefRO<Collector>>().WithAll<ShipCargo, Orbiter>().WithEntityAccess())
            {
                if (order.ValueRO.Offer.Deal.Waiting)
                {
                    sellers.Add(ship);
                }
            }
            foreach (var ship in sellers)
            {
                SettleCargo(ref state, ship);
            }
        }

        private void SettleCargo(ref SystemState state, Entity ship)
        {
            var manager = state.EntityManager;
            var order = manager.GetComponentData<Collector>(ship);
            if (!Recall(ref state, ref order.Offer.Deal))
            {
                Close(ref state, ref order.Offer.Deal, Pay(ref state, ref order, ship));
            }
            if (order.Offer.Deal.Refused)
            {
                // The cells stay aboard.
                order.Finish();
            }
            manager.SetComponentData(ship, order);
            order.Berthed = StationBerth.Waiting(manager, ship);
            manager.SetComponentData(ship, order);
        }

        private Refusal Pay(ref SystemState state, ref Collector order, Entity ship)
        {
            var manager = state.EntityManager;
            var cargo = manager.GetComponentData<ShipCargo>(ship);
            if (cargo.Count != order.Offer.Cells ||
                !StationBerth.TryBuyer(manager, order.Target, StationBerth.Reach(manager, ship), out var berth, out var buyer) ||
                !StationBerth.InFormation(manager.GetComponentData<Orbiter>(ship), berth))
            {
                return Refusal.NotDocked;
            }
            var paid = (long)cargo.Count * buyer.Price;
            SystemAPI.GetSingletonRW<GameResources>().ValueRW.Cash += paid;
            // A ship that only comes for a refit may have an empty hold. That is no sale, but it waits in this berth.
            var sales = cargo.Count > 0 ? 1 : 0;
            order.LastSale = new CargoSale
            {
                Number = order.LastSale.Number + sales, Cells = cargo.Count, Paid = paid, Buyer = order.Target
            };
            cargo.Count = 0;
            manager.SetComponentData(ship, cargo);
            order.Finish();
            return Refusal.None;
        }

        private void SettleFuel(ref SystemState state)
        {
            foreach (var (order, fuel, orbit, ship) in SystemAPI.Query<RefRW<Collector>, RefRW<ShipFuel>, RefRO<Orbiter>>()
                         .WithEntityAccess())
            {
                ref var refill = ref order.ValueRW.Refill;
                if (!refill.Deal.Waiting)
                {
                    continue;
                }
                if (!Recall(ref state, ref refill.Deal))
                {
                    Close(ref state, ref refill.Deal, Pay(ref state, ref refill, order.ValueRO.Target, ref fuel.ValueRW, orbit.ValueRO,
                        StationBerth.Reach(state.EntityManager, ship)));
                }
                if (refill.Due <= 0)
                {
                    // Nothing was bought, or all of it is in the tank already.
                    order.ValueRW.Finish();
                }
            }
        }

        private Refusal Pay(ref SystemState state, ref FuelPurchase refill, Entity station, ref ShipFuel tank, Orbiter ship, float reach)
        {
            if (!StationBerth.TryDepot(state.EntityManager, station, reach, out var berth, out var depot) ||
                !StationBerth.InFormation(ship, berth))
            {
                return Refusal.NotDocked;
            }
            // The balance may fall below zero.
            var (amount, bill) = depot.Sell(tank);
            SystemAPI.GetSingletonRW<GameResources>().ValueRW.Cash -= bill;
            refill.Due = amount;
            refill.Pour(ref tank, refill.Worked, depot);
            return Refusal.None;
        }

        // True if this number has been answered before. It gets the same answer, and nothing happens again.
        private bool Recall(ref SystemState state, ref Deal deal)
        {
            var settled = SystemAPI.GetSingletonBuffer<SettledDeal>(true);
            foreach (var old in settled)
            {
                if (old.Value.Id == deal.Id)
                {
                    deal = old.Value;
                    deal.Repeated = true;
                    return true;
                }
            }
            if (settled.Length < Remembered || deal.Id > settled[0].Value.Id)
            {
                return false;
            }
            // Too old to tell whether it was paid. Better ask anew than pay twice.
            deal = new Deal { Id = deal.Id, State = DealState.Refused, Reason = Refusal.Forgotten, Repeated = true };
            return true;
        }

        private void Close(ref SystemState state, ref Deal deal, Refusal reason)
        {
            deal.State = reason == Refusal.None ? DealState.Accepted : DealState.Refused;
            deal.Reason = reason;
            var settled = SystemAPI.GetSingletonBuffer<SettledDeal>();
            if (settled.Length == Remembered)
            {
                settled.RemoveAt(0);
            }
            settled.Add(new SettledDeal { Value = deal });
        }
    }

    // Ships reach their buyers and depots during a step. An answer in the same step keeps them on schedule at every speed.
    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(CollectionSystem))]
    [UpdateBefore(typeof(LocalToWorldSystem))]
    internal partial class CargoPaymentSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            World.GetExistingSystem<LedgerSystem>().Update(World.Unmanaged);
        }
    }
}
