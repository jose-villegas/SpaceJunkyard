using System.Text;
using NUnit.Framework;
using SpaceJunkyard.Tests.Garbage;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.Tests.Ships
{
    // Two ships around one body, and the one place that takes and pays money for them.
    public class FleetTests
    {
        private Unity.Entities.World _world;
        private EntityManager _manager;
        private Entity _body;
        private Entity _buyer;

        internal Unity.Entities.World World => _world;
        internal EntityManager Manager => _manager;
        internal Entity Body => _body;
        internal Entity Buyer => _buyer;

        internal long Cash
        {
            get => CollectionTests.Cash(_manager);
            set
            {
                using var query = _manager.CreateEntityQuery(typeof(GameResources));
                query.SetSingleton(new GameResources { Cash = value });
            }
        }

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("Fleet");
            _manager = _world.EntityManager;
            _body = CollectionTests.CreateRing(_world, 4);
            _manager.AddComponentData(CollectionTests.CreateBody(_manager, 1000), new Sunlight { Range = 1100 });
            _buyer = CollectionTests.AddBuyer(_manager, _body);
            foreach (var buyer in new[] { _buyer, CollectionTests.AddBuyer(_manager, _body, 40) })
            {
                _manager.AddComponentData(Station(buyer), new ShipBuilder());
            }
            var prefab = _manager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(LocalToWorld));
            ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi()).Outfit(_manager, prefab, "Mochi");
            _manager.CreateSingleton(new ShipSlip { Prefab = prefab, Body = _body, Start = new Orbiter(26, 0.88), MostShips = 2 });
            _manager.CreateSingleton<ShipSelection>();
            _world.CreateSystem<LedgerSystem>();
            _world.CreateSystem<ShipLaunchSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            _world.Dispose();
        }

        [Test]
        public void SecondShipComesFromAnEmptyBerthAndLeavesTheFirstAlone()
        {
            var first = Launch();
            Assert.AreEqual(200, Cash);
            Cash = 1000;
            Order(first, OrderAction.Collect);
            CollectionTests.SolarTick(_world, 1);
            var target = Work(first).Target;
            Assert.AreNotEqual(Entity.Null, target);

            // The new one is built to the same design, not with the same load.
            _manager.SetComponentData(first, new ShipCargo { Count = 9, Capacity = 24 });
            var second = Buy(first);
            Assert.AreEqual(0, _manager.GetComponentData<ShipCargo>(second).Count);
            Assert.AreEqual(200, Cash);
            Assert.AreEqual(target, Work(first).Target, "Its order goes on");
            Assert.AreEqual((1, 2), (Number(first), Number(second)));
            Assert.AreEqual("Mochi 2", _manager.GetComponentData<ShipName>(second).Value.ToString());
            ShipBlueprintTests.AssertFliesLike(ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi()), _manager, second);
            Assert.AreEqual(Design(first).Number, Design(second).Number, "Two ships, one design");
            Assert.AreEqual(800, Design(second).Price);
            Assert.AreEqual(_manager.GetBuffer<DesignPart>(first).Length, _manager.GetBuffer<DesignPart>(second).Length);
            Assert.AreEqual(second, Selected);
            Assert.IsTrue(InBerth(second, _buyer) || InBerth(second, Anchor(40)));
            Assert.AreEqual(CollectionPhase.Idle, Work(second).Phase);
        }

        [Test]
        public void TheBerthOfTheOldShipIsNotGivenToTheNewOne()
        {
            var first = Launch();
            Moor(first, _buyer);
            Cash = 1000;
            Assert.IsTrue(InBerth(Buy(first), Anchor(40)));
        }

        // From ignition on it is bound for its target, but still where it was.
        [Test]
        public void NewShipKeepsClearOfOneThatHasJustLeftItsBerth()
        {
            var first = Launch();
            Moor(first, _buyer);
            Order(first, OrderAction.Collect);
            for (var i = 0; i < 3600 && !Flight(first).Burning; i++)
            {
                CollectionTests.SolarTick(_world, 1);
            }
            Assert.IsTrue(Flight(first).Remaining > 0 && Flight(first).Burning, "On its way");
            Cash = 1000;
            var second = Buy(first);
            Assert.IsTrue(InBerth(second, Anchor(40)));
            var apart = _manager.GetComponentData<Orbiter>(first).Distance(_manager.GetComponentData<Orbiter>(second));
            Assert.GreaterOrEqual(apart, 2 * StationBerth.SnugReach);
        }

        [Test]
        public void PaidShipHoldsItsBerthUntilItIsBuiltAndThenGetsItsNumber()
        {
            var first = Launch();
            using (var query = _manager.CreateEntityQuery(typeof(ShipSlip)))
            {
                query.GetSingletonRW<ShipSlip>().ValueRW.MostShips = 3;
            }
            Cash = 5000;
            var paid = Ask(first);
            var late = Ask(first);
            _world.GetExistingSystem<LedgerSystem>().Update(_world.Unmanaged);
            Assert.AreEqual(Refusal.None, _manager.GetComponentData<ShipLaunch>(paid).Deal.Reason);
            Assert.AreEqual(Refusal.NoYard, _manager.GetComponentData<ShipLaunch>(late).Deal.Reason);
            Assert.AreEqual((4200L, 1), (Cash, Ships()));
            _manager.DestroyEntity(late);

            var third = Buy(first);
            var second = _manager.GetComponentData<ShipLaunch>(paid).Ship;
            Assert.AreEqual((3400L, 3), (Cash, Ships()));
            Assert.AreNotEqual(InBerth(second, _buyer), InBerth(third, _buyer));
            Assert.AreNotEqual(InBerth(second, Anchor(40)), InBerth(third, Anchor(40)));
            foreach (var ship in new[] { second, third })
            {
                Assert.AreEqual($"Mochi {Number(ship)}", _manager.GetComponentData<ShipName>(ship).Value.ToString());
            }
            Assert.AreEqual(5, Number(second) + Number(third));
        }

        [Test]
        public void SameNumberPaysOnce()
        {
            var first = Launch();
            Cash = 5000;
            var request = Ask(first);
            var copy = _manager.Instantiate(request);
            Settle();
            Settle();
            Assert.AreEqual(4200, Cash);
            Assert.AreEqual(2, Ships());
            var one = _manager.GetComponentData<ShipLaunch>(request);
            var other = _manager.GetComponentData<ShipLaunch>(copy);
            Assert.IsTrue(one.Deal.Accepted && other.Deal.Accepted, "The same question gets the same answer");
            Assert.IsTrue(one.Deal.Repeated != other.Deal.Repeated);

            // So long ago that nobody knows.
            for (var i = 0; i < LedgerSystem.Remembered; i++)
            {
                _manager.DestroyEntity(Ask(first, true));
            }
            var old = _manager.GetComponentData<ShipLaunch>(request);
            old.Deal = new Deal { Id = old.Deal.Id, State = DealState.Asked };
            old.Ship = Entity.Null;
            _manager.SetComponentData(request, old);
            Settle();
            Assert.AreEqual(Refusal.Forgotten, _manager.GetComponentData<ShipLaunch>(request).Deal.Reason);
            Assert.AreEqual(4200, Cash);
            Assert.AreEqual(2, Ships());
        }

        [Test]
        public void LateAnswerChangesNothingUntilItComes()
        {
            var first = Launch();
            Cash = 1000;
            Answering(false);
            var request = Ask(first);
            Order(first, OrderAction.Collect);
            for (var i = 0; i < 5; i++)
            {
                CollectionTests.SolarTick(_world, 1);
                _world.GetExistingSystem<ShipLaunchSystem>().Update(_world.Unmanaged);
            }
            Assert.IsTrue(_manager.GetComponentData<ShipLaunch>(request).Deal.Waiting);
            Assert.AreEqual((1000L, 1), (Cash, Ships()));
            Assert.AreNotEqual(Entity.Null, Work(first).Target, "The rest of the game goes on");
            Answering(true);
            Settle();
            Assert.AreEqual((200L, 2), (Cash, Ships()));
        }

        [Test]
        public void RefusalsSayWhyAndCostNothing()
        {
            var first = Launch();
            Cash = 799;
            Assert.AreEqual(Refusal.Money, Refused(first));
            foreach (var slot in new[] { 16, 40 })
            {
                _manager.SetComponentData(Station(Anchor(slot)), new ShipBuilder { Fee = 500 });
            }
            Cash = 1299;
            Assert.AreEqual(Refusal.Money, Refused(first), "The station wants its fee too");
            _manager.RemoveComponent<ShipBuilder>(Station(Anchor(40)));
            Moor(first, _buyer);
            Cash = 5000;
            Assert.AreEqual(Refusal.NoYard, Refused(first), "The only yard is taken");
            _manager.AddComponentData(Station(Anchor(40)), new ShipBuilder { Fee = 500 });
            Buy(first);
            Assert.AreEqual(3700, Cash);
            Assert.AreEqual(Refusal.FleetFull, Refused(first));
        }

        [Test]
        public void AShipIsOnlyPaidAtThePriceThePlayerSaidYesTo([Values(0, 500)] int later)
        {
            var first = Launch();
            Cash = 5000;
            void Charge(int fee)
            {
                foreach (var slot in new[] { 16, 40 })
                {
                    _manager.SetComponentData(Station(Anchor(slot)), new ShipBuilder { Fee = fee });
                }
            }
            Charge(100);
            var request = Ask(first);
            Charge(later);
            Settle();
            var deal = _manager.GetComponentData<ShipLaunch>(request).Deal;
            Assert.AreEqual((DealState.Refused, Refusal.Price), (deal.State, deal.Reason));
            Assert.AreEqual((5000L, 1), (Cash, Ships()));
        }

        [Test]
        public void NewGameCountsFromOne()
        {
            var first = Launch();
            Cash = 1000;
            var second = Buy(first);
            _manager.DestroyEntity(first);
            _manager.DestroyEntity(second);
            var again = Launch();
            Assert.AreEqual((1, 1), (Number(again), Design(again).Number));
            Assert.AreEqual(200, Cash);
        }

        [Test]
        public void CargoWaitsAboardForAnAnswerAndIsPaidOnce()
        {
            var ship = Launch();
            Cash = 0;
            Moor(ship, _buyer);
            Load(ship, 7);
            Order(ship, OrderAction.Sell);
            Answering(false);
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 10);
            for (var i = 0; i < 5; i++)
            {
                CollectionTests.SolarTick(_world, 10);
            }
            Assert.AreEqual((0L, 7), (Cash, Load(ship)));
            Assert.AreEqual(CollectionPhase.FlyingToBuyer, Work(ship).Phase);
            Assert.IsTrue(InBerth(ship, _buyer), "Still in the berth");
            Assert.AreEqual("Earth/0/16", Work(ship).Offer.Station.ToString());
            Answering(true);
            Settle();
            Settle();
            Assert.AreEqual((91L, 0), (Cash, Load(ship)));
            Assert.AreEqual((CollectionPhase.Idle, 1), (Work(ship).Phase, Work(ship).LastSale.Number));
            Assert.IsTrue(Work(ship).Berthed);
        }

        [Test]
        public void RefusedCargoStaysAboardUntilTheNextOrder()
        {
            var ship = Launch();
            Cash = 0;
            Moor(ship, _buyer);
            Load(ship, 7);
            Order(ship, OrderAction.Sell);
            Answering(false);
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 10);
            CollectionTests.SolarTick(_world, 1);
            Assert.IsTrue(Work(ship).Offer.Deal.Waiting);
            _manager.SetEnabled(Station(_buyer), false);
            _manager.SetEnabled(Station(Anchor(40)), false);
            Answering(true);
            Settle();
            Assert.AreEqual((0L, 7), (Cash, Load(ship)));
            Assert.AreEqual((CollectionPhase.Idle, Refusal.NotDocked), (Work(ship).Phase, Work(ship).Offer.Deal.Reason));
            _manager.SetEnabled(Station(_buyer), true);
            CollectionTests.SolarTick(_world, 20);
            Assert.AreEqual((0L, 7), (Cash, Load(ship)));
            Order(ship, OrderAction.Sell);
            // It folds its panels first.
            for (var i = 0; i < 20; i++)
            {
                CollectionTests.SolarTick(_world, 1);
            }
            Assert.AreEqual((91L, 0), (Cash, Load(ship)));
        }

        [Test]
        public void LookingAtAnotherShipChangesNoOrder()
        {
            Assert.AreEqual(Trip(false), Trip(true));
        }

        [Test]
        public void TwoShipsNeverShareAPlace()
        {
            var first = Launch();
            Cash = 1000;
            var second = Buy(first);
            var spawn = _world.GetExistingSystem<GarbageSpawnSystem>();
            var sales = 0;
            for (var step = 0; step < 1440; step++)
            {
                foreach (var ship in new[] { first, second })
                {
                    if (Work(ship).Phase == CollectionPhase.Idle)
                    {
                        Order(ship, CollectionTests.Next(_manager, ship));
                    }
                }
                CollectionTests.SolarTick(_world, 5);
                spawn.Update(_world.Unmanaged);
                var (one, other) = (Work(first), Work(second));
                if (one.Target != Entity.Null && one.Target == other.Target)
                {
                    Assert.AreNotEqual(Berth(one), Berth(other), $"Both bound for {one.Target} after {5 * step} s");
                }
                if (Resting(first) && Resting(second))
                {
                    var apart = _manager.GetComponentData<Orbiter>(first).Distance(_manager.GetComponentData<Orbiter>(second));
                    Assert.GreaterOrEqual(apart, 2 * StationBerth.SnugReach, $"After {5 * step} s");
                }
                sales = one.LastSale.Number + other.LastSale.Number;
            }
            Assert.Greater(sales, 1, "Both kept working");
        }

        [Test]
        public void EitherShipCanBeRefittedAndOnlyThatOneChanges()
        {
            var first = Launch();
            Cash = 1000;
            var second = Buy(first);
            Cash = 1000;
            foreach (var (ship, other, slot) in new[] { (first, second, 16), (second, first, 40) })
            {
                Moor(ship, Anchor(slot));
                var before = _manager.GetComponentData<ShipCargo>(other).Capacity;
                var design = Design(other).Number;
                Assert.IsTrue(RefitBay.TryOpen(_manager, ship));
                var larger = ShipBlueprintTests.Mochi("hold.large");
                var specs = ShipBlueprintTests.Derive(larger);
                var request = ShipRefit.Request(_manager, new ShipRefit { Ship = ship, Name = ShipName.From("Big"), Specs = specs });
                ShipDesign.Store(_manager, request, larger, specs.Price);
                Settle();
                Assert.IsTrue(_manager.GetComponentData<ShipRefit>(request).Accepted);
                RefitBay.Close(_manager);
                _manager.DestroyEntity(request);
                Assert.AreEqual(40, _manager.GetComponentData<ShipCargo>(ship).Capacity);
                Assert.AreEqual(before, _manager.GetComponentData<ShipCargo>(other).Capacity);
                Assert.AreEqual(design, Design(other).Number);
                Assert.AreNotEqual(design, Design(ship).Number);
            }
            Assert.AreEqual(700, Cash);
        }

        // The number of the ship that is copied, and that of its twin.
        [TestCase("Mochi", 1, 2, "Mochi 2")]
        [TestCase("Mochi 2", 2, 3, "Mochi 3")]
        [TestCase("Area 51", 1, 2, "Area 51 2")]
        [TestCase("Apollo 13 B", 1, 2, "Apollo 13 B 2")]
        [TestCase("7", 1, 2, "7 2")]
        public void TwinsCountUp(string name, int own, int number, string expected)
        {
            Assert.AreEqual(expected, ShipLaunch.Number(ShipLaunch.Unnumbered(name, own), number));
        }

        [TestCase("Mochi 2", 2, "Mochi")]
        [TestCase("Area 51", 1, "Area 51")]
        [TestCase("Area 51", 2, "Area 51")]
        [TestCase("Apollo 1", 1, "Apollo 1")]
        [TestCase("Area 51 3", 3, "Area 51")]
        public void OnlyTheNumberOfTheGameComesOff(string name, int number, string expected)
        {
            Assert.AreEqual(expected, ShipLaunch.Unnumbered(name, number));
        }

        [Test]
        public void LongNamesKeepTheirNumber()
        {
            foreach (var letter in new[] { "W", "モ", "\U0001F680" })
            {
                var name = ShipLaunch.Number(new StringBuilder().Insert(0, letter, 40).ToString(), 12);
                Assert.AreEqual(name, ShipName.From(name).Value.ToString());
                StringAssert.EndsWith(letter + " 12", name);
            }
        }

        // What both ships and the money come to after half an hour, with or without looking from one to the other.
        private string Trip(bool looking)
        {
            TearDown();
            SetUp();
            var first = Launch();
            Cash = 1000;
            var second = Buy(first);
            Load(second, 5);
            Order(first, OrderAction.Collect);
            Order(second, OrderAction.Sell);
            using var query = _manager.CreateEntityQuery(typeof(ShipSelection));
            for (var i = 0; i < 1800; i++)
            {
                if (looking)
                {
                    query.SetSingleton(new ShipSelection { Ship = i % 3 == 0 ? first : second });
                }
                CollectionTests.SolarTick(_world, 1);
            }
            Assert.AreEqual(265, Cash);
            Assert.Greater(Load(first), 0);
            var result = new StringBuilder();
            foreach (var ship in new[] { first, second })
            {
                result.Append($"{Work(ship).Phase} {Load(ship)} {_manager.GetComponentData<Orbiter>(ship).CurrentAngle:R} ");
                result.Append($"{_manager.GetComponentData<ShipFuel>(ship).Remaining:R}\n");
            }
            return result.ToString();
        }

        internal Entity Launch(float burnSeconds = 0)
        {
            var design = ShipBlueprintTests.Mochi();
            var specs = ShipBlueprintTests.Derive(design);
            if (burnSeconds > 0)
            {
                specs.Balance(burnSeconds);
            }
            var request = ShipLaunch.Request(_manager, new ShipLaunch { Name = ShipName.From("Mochi"), Specs = specs, Funds = 1000 });
            ShipDesign.Store(_manager, request, design, specs.Price, burnSeconds: burnSeconds);
            return Deliver(request);
        }

        internal Entity Buy(Entity model)
        {
            return Deliver(Ask(model));
        }

        internal Entity Ask(Entity model, bool settle = false)
        {
            new BerthSearch(_manager).TryNearest(_manager, model, out var berth);
            var request = ShipLaunch.RequestTwin(_manager, model, berth.Station, Design(model).Price + berth.Fee);
            if (settle)
            {
                Settle();
            }
            return request;
        }

        private Refusal Refused(Entity model)
        {
            var (cash, ships) = (Cash, Ships());
            var request = Ask(model, true);
            var deal = _manager.GetComponentData<ShipLaunch>(request).Deal;
            _manager.DestroyEntity(request);
            Assert.IsTrue(deal.Refused);
            Assert.AreEqual((cash, ships), (Cash, Ships()));
            return deal.Reason;
        }

        private Entity Deliver(Entity request)
        {
            Settle();
            var launch = _manager.GetComponentData<ShipLaunch>(request);
            Assert.AreEqual(Refusal.None, launch.Deal.Reason);
            Assert.AreNotEqual(Entity.Null, launch.Ship);
            _manager.DestroyEntity(request);
            return launch.Ship;
        }

        internal void Pay()
        {
            _world.GetExistingSystem<LedgerSystem>().Update(_world.Unmanaged);
        }

        internal void Settle()
        {
            Pay();
            _world.GetExistingSystem<ShipLaunchSystem>().Update(_world.Unmanaged);
        }

        // Whether anyone is there to answer.
        internal void Answering(bool answering)
        {
            _world.Unmanaged.ResolveSystemStateRef(_world.GetExistingSystem<LedgerSystem>()).Enabled = answering;
        }

        // Paid off and waiting in this berth.
        internal void Moor(Entity ship, Entity buyer)
        {
            var order = Work(ship);
            order.Finish();
            order.LastSale.Buyer = buyer;
            _manager.SetComponentData(ship, order);
            _manager.SetComponentData(ship, default(OrbitTransfer));
            _manager.SetComponentData(ship, BerthOf(buyer));
        }

        internal void Order(Entity ship, OrderAction action, Entity place = default)
        {
            _manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = action, Place = place });
        }

        internal void Load(Entity ship, int cells)
        {
            var cargo = _manager.GetComponentData<ShipCargo>(ship);
            cargo.Count = cells;
            _manager.SetComponentData(ship, cargo);
        }

        internal int Load(Entity ship)
        {
            return _manager.GetComponentData<ShipCargo>(ship).Count;
        }

        internal Collector Work(Entity ship)
        {
            return _manager.GetComponentData<Collector>(ship);
        }

        private static bool Berth(in Collector order)
        {
            return order.ToBerth;
        }

        private bool Resting(Entity ship)
        {
            return Flight(ship).Remaining <= 0;
        }

        private OrbitTransfer Flight(Entity ship)
        {
            return _manager.GetComponentData<OrbitTransfer>(ship);
        }

        private ShipDesign Design(Entity ship)
        {
            return _manager.GetComponentData<ShipDesign>(ship);
        }

        private int Number(Entity ship)
        {
            return _manager.GetComponentData<ShipNumber>(ship).Value;
        }

        internal Entity ShipAt(int number)
        {
            using var query = _manager.CreateEntityQuery(typeof(ShipNumber));
            using var ships = query.ToEntityArray(Allocator.Temp);
            foreach (var ship in ships)
            {
                if (Number(ship) == number)
                {
                    return ship;
                }
            }
            return Entity.Null;
        }

        internal int Ships()
        {
            using var query = _manager.CreateEntityQuery(typeof(ShipNumber));
            return query.CalculateEntityCount();
        }

        private Entity Selected
        {
            get
            {
                using var query = _manager.CreateEntityQuery(typeof(ShipSelection));
                return query.GetSingleton<ShipSelection>().Resolve(_manager);
            }
        }

        private Entity Anchor(int slot)
        {
            return _manager.GetBuffer<OrbitalAreaBufferEntry>(_body)[slot].Entity;
        }

        private Entity Station(Entity anchor)
        {
            return _manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
        }

        private Orbiter BerthOf(Entity buyer)
        {
            return _manager.GetComponentData<CargoBuyer>(Station(buyer)).Berth(_manager.GetComponentData<Orbiter>(buyer));
        }

        private bool InBerth(Entity ship, Entity buyer)
        {
            return StationBerth.InFormation(_manager.GetComponentData<Orbiter>(ship), BerthOf(buyer));
        }
    }
}
