using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;

namespace SpaceJunkyard.Tests.Garbage
{
    // A ship does what the player orders, where the player orders it, and pays for its fuel.
    public class OrderTests
    {
        private const int Depot = 8;
        private const int Buyer = 16;

        private Unity.Entities.World _world;
        private EntityManager _manager;
        private Entity _body;

        private long Cash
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
            Build(1);
        }

        private void Build(int cells)
        {
            _world = new Unity.Entities.World("Orders");
            _manager = _world.EntityManager;
            _body = CollectionTests.CreateRing(_world, cells);
            CollectionTests.AddBuyer(_manager, _body);
            CollectionTests.AddBuyer(_manager, _body, 40);
            _manager.AddComponentData(CollectionTests.CreateBody(_manager, 1000), new Sunlight { Range = 1100 });
        }

        [TearDown]
        public void TearDown()
        {
            _world.Dispose();
        }

        [Test]
        public void NothingStartsWithoutAnOrder([Values(0, 0.15)] double fuel, [Values(0, 5, 24)] int cells,
            [Values(0.5, 180)] double charge, [Values(0, Depot, Buyer)] int at)
        {
            var place = at == Depot ? CollectionTests.DepotBerth(_manager, _body, Depot) : at == Buyer ? BuyerBerth(Buyer) : new Orbiter(26, 0.88);
            var ship = Ship(place, fuel);
            _manager.SetComponentData(ship, new ShipCargo { Count = cells, Capacity = 24 });
            _manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8) { Remaining = charge });
            Cash = 1000;
            for (var i = 0; i < 20; i++)
            {
                CollectionTests.SolarTick(_world, 60);
                Assert.AreEqual((CollectionPhase.Idle, Entity.Null), (Work(ship).Phase, Work(ship).Target));
            }
            Assert.AreEqual((fuel, cells, 1000L), (Fuel(ship), _manager.GetComponentData<ShipCargo>(ship).Count, Cash));
            Assert.AreEqual(0, _manager.GetComponentData<OrbitTransfer>(ship).Remaining);
        }

        [TestCase(OrderAction.Collect, 0, 8, 16, 24, 32, 40, 48, 56, 64)]
        [TestCase(OrderAction.Refuel, 8, 32, 56)]
        [TestCase(OrderAction.Sell, 16, 40)]
        public void AnOrderGoesToThePlaceItNames(object action, params int[] slots)
        {
            foreach (var slot in slots)
            {
                var ship = Ship(new Orbiter(26, 0.88), 0.14);
                _manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 24 });
                Order(ship, (OrderAction)action, slot);
                CollectionTests.SolarTick(_world, 1);
                Assert.AreEqual(Anchor(slot), Work(ship).Target, $"Slot {slot}");
                var flight = _manager.GetComponentData<OrbitTransfer>(ship);
                Assert.Greater(flight.Remaining, 0);
                CollectionTests.StepOrbits(_world, (float)flight.Remaining + 1);
                var station = _manager.GetComponentData<Orbiter>(Anchor(slot));
                var goal = (OrderAction)action switch
                {
                    OrderAction.Collect => _manager.GetComponentData<GarbagePatch>(Anchor(slot)).PocketOrbit(station),
                    OrderAction.Refuel => CollectionTests.DepotBerth(_manager, _body, slot),
                    _ => BuyerBerth(slot)
                };
                Assert.IsTrue(StationBerth.InFormation(_manager.GetComponentData<Orbiter>(ship), goal), $"Slot {slot}");
                _manager.DestroyEntity(ship);
            }
        }

        [Test]
        public void AShipThatIsShortOfEnergyChargesAndThenLeavesForItsPlace()
        {
            var ship = Ship(new Orbiter(26, 0.88), 0.14);
            _manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8) { Remaining = 5, Ignition = 10 });
            Order(ship, OrderAction.Collect, 48);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual((CollectionPhase.Searching, Anchor(48)), (Work(ship).Phase, Work(ship).Target));
            for (var i = 0; i < 1200 && Work(ship).Phase == CollectionPhase.Searching; i++)
            {
                CollectionTests.SolarTick(_world, 1);
            }
            Assert.AreEqual((CollectionPhase.WaitingForBurn, Anchor(48)), (Work(ship).Phase, Work(ship).Target));
            Assert.GreaterOrEqual(_manager.GetComponentData<ShipEnergy>(ship).Remaining, 20);
        }

        // The first cell settles after seven seconds and one more every second.
        [TestCase(0.25f, 86)]
        [TestCase(0.5f, 43)]
        [TestCase(4.3f, 5)]
        [TestCase(21.5f, 1)]
        public void CollectStaysUntilTheHoldIsFullAndTakesAsLongAtAnyStep(float step, int steps)
        {
            TearDown();
            Build(30);
            var ship = AtPocket(24, 20);
            var order = Work(ship);
            order.SecondsPerPiece = 0.3f;
            _manager.SetComponentData(ship, order);
            var control = _manager.GetComponentData<GarbageSpawnControl>(Anchor(24));
            control.NextReleaseTime = 0;
            _manager.SetComponentData(Anchor(24), control);
            for (var i = 0; i < steps; i++)
            {
                CollectionTests.SolarTick(_world, step, true);
            }
            Assert.AreEqual((16, CollectionPhase.WaitingForDebris, Anchor(24)), (Cells(ship), Work(ship).Phase, Work(ship).Target));
            CollectionTests.SolarTick(_world, 2, true);
            Assert.AreEqual((18, CollectionPhase.WaitingForDebris), (Cells(ship), Work(ship).Phase));
            CollectionTests.SolarTick(_world, 10, true);
            CollectionTests.SolarTick(_world, 60, true);
            Assert.AreEqual((20, CollectionPhase.Idle, Entity.Null), (Cells(ship), Work(ship).Phase, Work(ship).Target));
        }

        // All cells are there from the start, so only the collector sets the pace.
        [Test]
        public void TheCollectorKeepsItsPaceAtAnyStep([Values(0.25f, 0.5f, 9.5f)] float step)
        {
            var ship = AtPocket(24, 24);
            var pocket = _manager.GetBuffer<GarbageInstanceEntry>(Anchor(24));
            for (var i = 0; i < 15; i++)
            {
                pocket.Add(new GarbageInstanceEntry(Entity.Null, 0));
            }
            // Each takes its second, and none of them is a cell any more.
            for (var time = 0f; time < 9.5f; time += step)
            {
                CollectionTests.SolarTick(_world, step);
            }
            Assert.AreEqual(5, _manager.GetBuffer<GarbageInstanceEntry>(Anchor(24)).Length);
            Assert.AreEqual((CollectionPhase.Collecting, 0), (Work(ship).Phase, Cells(ship)));
        }

        [Test]
        public void AShipAtItsPocketLeavesForAnyOtherOrder([Values(OrderAction.Sell, OrderAction.Refuel, OrderAction.Collect)] object asked,
            [Values] bool waiting)
        {
            var (action, slot) = ((OrderAction)asked, (OrderAction)asked switch
            {
                OrderAction.Sell => Buyer,
                OrderAction.Refuel => Depot,
                _ => 48
            });
            var ship = AtPocket(24, 24);
            _manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0.14 });
            _manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 24 });
            if (!waiting)
            {
                _manager.GetBuffer<GarbageInstanceEntry>(Anchor(24)).Add(new GarbageInstanceEntry(Entity.Null, 0));
                _manager.GetBuffer<GarbageInstanceEntry>(Anchor(24)).Add(new GarbageInstanceEntry(Entity.Null, 0));
                CollectionTests.SolarTick(_world, 0.5f);
            }
            Assert.AreEqual(waiting ? CollectionPhase.WaitingForDebris : CollectionPhase.Collecting, Work(ship).Phase);
            Order(ship, action, slot);
            CollectionTests.SolarTick(_world, 0.5f);
            Assert.AreEqual((action, Anchor(slot)), (Work(ship).Action, Work(ship).Target));
            Assert.Greater(_manager.GetComponentData<OrbitTransfer>(ship).Remaining, 0);
            Assert.AreEqual(5, Cells(ship), "It takes along what it has");
            Order(ship, OrderAction.Collect, 24);
            CollectionTests.SolarTick(_world, 0.5f);
            Assert.AreEqual((action, Anchor(slot)), (Work(ship).Action, Work(ship).Target), "On its way it is busy");
        }

        [Test]
        public void AnOrderThatNoPlaceCanServeLeavesTheShipAtItsPocket()
        {
            var ship = AtPocket(24, 24);
            _manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 24 });
            _manager.SetEnabled(Station(Buyer), false);
            Order(ship, OrderAction.Sell, Buyer);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual((OrderAction.Collect, CollectionPhase.WaitingForDebris, Anchor(24)),
                (Work(ship).Action, Work(ship).Phase, Work(ship).Target));
        }

        [Test]
        public void CollectEndsWhenItsStationIsGone([Values] bool waiting)
        {
            var ship = AtPocket(24, 24);
            if (!waiting)
            {
                _manager.GetBuffer<GarbageInstanceEntry>(Anchor(24)).Add(new GarbageInstanceEntry(Entity.Null, 0));
            }
            _manager.SetEnabled(Station(24), false);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual((CollectionPhase.Idle, Entity.Null), (Work(ship).Phase, Work(ship).Target));
        }

        // Without a role for the order, or closed, a place is not swapped for another one.
        [TestCase(OrderAction.Refuel, Buyer, false)]
        [TestCase(OrderAction.Sell, Depot, false)]
        [TestCase(OrderAction.Refuel, Depot, true)]
        [TestCase(OrderAction.Sell, Buyer, true)]
        [TestCase(OrderAction.Collect, 24, true)]
        public void APlaceThatCannotServeTheOrderIsNotReplaced(object action, int slot, bool closed)
        {
            var ship = Ship(new Orbiter(26, 0.88), 0.14);
            _manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 24 });
            _manager.SetEnabled(Station(slot), !closed);
            Order(ship, (OrderAction)action, slot);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual((CollectionPhase.Idle, Entity.Null), (Work(ship).Phase, Work(ship).Target));
        }

        [Test]
        public void ATankIsPaidOnceAtAnySpeedAndThroughABlackout([Values(1, 7, 120)] int step, [Values] bool blackout)
        {
            Charge(Depot, 600);
            Cash = 1000;
            var ship = Ship(CollectionTests.DepotBerth(_manager, _body, Depot), 0.05);
            Order(ship, OrderAction.Refuel, Depot);
            CollectionTests.SolarTick(_world, step);
            Assert.AreEqual((940L, 0.05), (Cash, Fuel(ship)), "Paid first");
            if (blackout)
            {
                var energy = _manager.GetComponentData<ShipEnergy>(ship);
                energy.Remaining = 0;
                _manager.SetComponentData(ship, energy);
            }
            for (var i = 0; i < 600 / step && Work(ship).Phase != CollectionPhase.Idle; i++)
            {
                CollectionTests.SolarTick(_world, step);
            }
            Assert.AreEqual(CollectionPhase.Idle, Work(ship).Phase);
            Assert.AreEqual(0.15, Fuel(ship), 1e-9);
            Assert.AreEqual(940, Cash);
        }

        // The ship arrives somewhere within a long step, and pumps from then on.
        [Test]
        public void ATankIsAsFullAfterTheSameTimeAtAnyStep([Values(7, 40)] int step)
        {
            var ship = Thirsty();
            var seen = new List<(double Fuel, long Cash)>();
            while (Work(ship).Phase != CollectionPhase.Idle && seen.Count < 3000 / step)
            {
                CollectionTests.SolarTick(_world, step);
                seen.Add((Fuel(ship), Cash));
            }
            Assert.AreEqual(CollectionPhase.Idle, Work(ship).Phase);
            Assert.AreEqual(1, Fuel(ship), 1e-9);

            TearDown();
            Build(1);
            ship = Thirsty();
            for (var i = 0; i < seen.Count; i++)
            {
                for (var second = 0; second < step; second++)
                {
                    CollectionTests.SolarTick(_world, 1);
                }
                Assert.AreEqual(seen[i].Fuel, Fuel(ship), 1e-6, $"After {(i + 1) * step} s");
                Assert.AreEqual(seen[i].Cash, Cash, $"After {(i + 1) * step} s");
            }
        }

        [Test]
        public void ADepotThatClosesInTheDarkHandsOverWhatIsPaidFor()
        {
            Charge(Depot, 600);
            Cash = 1000;
            var ship = Ship(CollectionTests.DepotBerth(_manager, _body, Depot), 0.05);
            Order(ship, OrderAction.Refuel, Depot);
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 10);
            using var suns = _manager.CreateEntityQuery(typeof(Sunlight));
            _manager.SetEnabled(suns.GetSingletonEntity(), false);
            _manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8) { Remaining = 0 });
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual(CollectionPhase.PausedRefill, Work(ship).Phase);
            Assert.Less(Fuel(ship), 0.1);
            _manager.SetEnabled(Station(Depot), false);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual(0, _manager.GetComponentData<ShipEnergy>(ship).Remaining, "Still dark");
            Assert.AreEqual((CollectionPhase.Idle, 940L), (Work(ship).Phase, Cash));
            Assert.AreEqual(0.15, Fuel(ship), 1e-9);
        }

        // 0.13 are free, for $78.
        [TestCase(100, 22)]
        [TestCase(78, 0)]
        [TestCase(30, -48)]
        [TestCase(0, -78)]
        [TestCase(-50, -128)]
        public void ADepotFillsTheTankWhateverTheBalance(long cash, long left)
        {
            Charge(Depot, 600);
            Cash = cash;
            var ship = Ship(CollectionTests.DepotBerth(_manager, _body, Depot), 0.02);
            Order(ship, OrderAction.Refuel, Depot);
            for (var i = 0; i < 20; i++)
            {
                CollectionTests.SolarTick(_world, 10);
            }
            Assert.AreEqual((CollectionPhase.Idle, left), (Work(ship).Phase, Cash));
            Assert.AreEqual(0.15, Fuel(ship), 1e-9);
        }

        [Test]
        public void ASaleBringsADebtUpAgain()
        {
            Cash = -40;
            var ship = Ship(BuyerBerth(Buyer), 0.05);
            _manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 24 });
            Order(ship, OrderAction.Sell, Buyer);
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual((25L, CollectionPhase.Idle), (Cash, Work(ship).Phase));
        }

        [TestCase(Depot, 600, 910)]
        [TestCase(32, 0, 1000)]
        [TestCase(56, 100, 985)]
        public void EachDepotChargesItsOwnPrice(int slot, int price, long left)
        {
            Charge(Depot, 600);
            Charge(32, 0);
            Charge(56, 100);
            Assert.AreEqual(price, _manager.GetComponentData<FuelDepot>(Station(slot)).Price);
            Cash = 1000;
            var ship = Ship(CollectionTests.DepotBerth(_manager, _body, slot), 0);
            Order(ship, OrderAction.Refuel, slot);
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 121);
            Assert.AreEqual(left, Cash);
            Assert.AreEqual(0.15, Fuel(ship), 1e-9);
        }

        [Test]
        public void OneStationCanBuyAndRefuel()
        {
            _manager.AddComponentData(Station(Buyer), new FuelDepot { DockDistance = 5, FullTankSeconds = 60, Price = 600 });
            Cash = 0;
            var ship = Ship(BuyerBerth(Buyer), 0.05);
            _manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 24 });
            Order(ship, OrderAction.Sell, Buyer);
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual((65L, CollectionPhase.Idle), (Cash, Work(ship).Phase));
            Order(ship, OrderAction.Refuel, Buyer);
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, (float)_manager.GetComponentData<OrbitTransfer>(ship).Remaining + 1);
            Assert.AreEqual(Anchor(Buyer), Work(ship).Target);
            CollectionTests.SolarTick(_world, 61);
            Assert.AreEqual(CollectionPhase.Idle, Work(ship).Phase);
            Assert.Greater(Fuel(ship), 0.13);
            Assert.Less(Cash, 65);
        }

        // The pump of the same habitat is the nearest depot, but not where the ship sells.
        [Test]
        public void ASaleNeedsFuelForTheWayFromTheBuyerToThePump()
        {
            var pump = new FuelDepot { DockDistance = 5, FullTankSeconds = 60 };
            _manager.AddComponentData(Station(Buyer), pump);
            var start = new Orbiter(26, 0.88);
            var trip = OrbitTransfer.Plan(start, BuyerBerth(Buyer), 59721).TotalDeltaV;
            var onward = OrbitTransfer.Plan(BuyerBerth(Buyer), pump.Berth(_manager.GetComponentData<Orbiter>(Anchor(Buyer))), 59721).TotalDeltaV;
            Assert.Greater(onward, 1e-4);
            foreach (var (share, target) in new[] { (0.5, Entity.Null), (1.01, Anchor(Buyer)) })
            {
                var ship = Ship(start, trip + share * onward);
                _manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 24 });
                Order(ship, OrderAction.Sell, Buyer);
                CollectionTests.SolarTick(_world, 1);
                Assert.AreEqual(target, Work(ship).Target, $"{share} of the way on");
                _manager.DestroyEntity(ship);
            }
        }

        // On its way to a depot, with a tank that takes two minutes to fill.
        private Entity Thirsty()
        {
            Charge(Depot, 600);
            Cash = 1000;
            var ship = Ship(new Orbiter(26, 0.88), 0);
            _manager.SetComponentData(ship, new ShipFuel(1) { Remaining = 0.14 });
            _manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8));
            Order(ship, OrderAction.Refuel, Depot);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual(CollectionPhase.FlyingToDepot, Work(ship).Phase);
            return ship;
        }

        // Idle, in full charge unless told otherwise.
        private Entity Ship(Orbiter orbit, double fuel)
        {
            var ship = CollectionTests.RequestShip(_manager, _body, orbit);
            _manager.SetComponentData(ship, default(CollectRequest));
            _manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = fuel });
            return ship;
        }

        // Arrived, with the pocket empty and an order to fill this hold there.
        private Entity AtPocket(int slot, int capacity)
        {
            _manager.GetBuffer<GarbageInstanceEntry>(Anchor(slot)).Clear();
            var station = _manager.GetComponentData<Orbiter>(Anchor(slot));
            var ship = Ship(_manager.GetComponentData<GarbagePatch>(Anchor(slot)).PocketOrbit(station), 0.15);
            _manager.SetComponentData(ship, new ShipCargo { Capacity = capacity });
            Order(ship, OrderAction.Collect, slot);
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual((CollectionPhase.WaitingForDebris, Anchor(slot)), (Work(ship).Phase, Work(ship).Target));
            return ship;
        }

        private int Cells(Entity ship)
        {
            return _manager.GetComponentData<ShipCargo>(ship).Count;
        }

        private void Order(Entity ship, OrderAction action, int slot)
        {
            _manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = action, Place = Anchor(slot) });
        }

        private void Charge(int slot, float price)
        {
            var depot = _manager.GetComponentData<FuelDepot>(Station(slot));
            depot.Price = price;
            _manager.SetComponentData(Station(slot), depot);
        }

        private Entity Anchor(int slot)
        {
            return _manager.GetBuffer<OrbitalAreaBufferEntry>(_body)[slot].Entity;
        }

        private Entity Station(int slot)
        {
            return CollectionTests.DepotStation(_manager, _body, slot);
        }

        private Orbiter BuyerBerth(int slot)
        {
            return _manager.GetComponentData<CargoBuyer>(Station(slot)).Berth(_manager.GetComponentData<Orbiter>(Anchor(slot)));
        }

        private Collector Work(Entity ship)
        {
            return _manager.GetComponentData<Collector>(ship);
        }

        private double Fuel(Entity ship)
        {
            return _manager.GetComponentData<ShipFuel>(ship).Remaining;
        }
    }
}
