using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Tests.Garbage;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Ships
{
    public class ShipRefitTests
    {
        private Unity.Entities.World _world;
        private EntityManager _manager;
        private Entity _body;
        private Entity _buyer;
        private Entity _ship;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("Refit");
            _manager = _world.EntityManager;
            _body = CollectionTests.CreateRing(_world);
            _buyer = CollectionTests.AddBuyer(_manager, _body);
            _manager.AddComponentData(CollectionTests.CreateBody(_manager, 1000), new Sunlight { Range = 1100 });
        }

        [TearDown]
        public void TearDown()
        {
            _world.Dispose();
        }

        [Test]
        public void AShipNeedsAHabitatAndAnEmptyHoldButNoPriorSale()
        {
            _ship = Equip(ShipBlueprintTests.Mochi(), Berth());
            CollectionTests.SolarTick(_world, 1);
            Assert.AreEqual(0, Order().LastSale.Number);
            Assert.AreEqual((_buyer, true), StationBerth.At(_manager, _ship, default));
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship), "A new ship can be refitted");
            RefitBay.Close(_manager);

            var cargo = _manager.GetComponentData<ShipCargo>(_ship);
            cargo.Count = 1;
            _manager.SetComponentData(_ship, cargo);
            Assert.AreEqual(OrderBlock.HoldNotEmpty, RefitBay.Block(_manager, _ship, _buyer));
            Assert.IsFalse(RefitBay.TryOpen(_manager, _ship));

            var berth = CollectionTests.DepotBerth(_manager, _body, 8);
            _manager.SetComponentData(_ship, berth);
            Assert.AreEqual((Entity.Null, true), StationBerth.At(_manager, _ship, default));
            Assert.AreEqual(OrderBlock.NeedHabitat, RefitBay.Block(_manager, _ship, Entity.Null));
            Assert.IsFalse(RefitBay.TryOpen(_manager, _ship));
            _manager.SetComponentData(_ship, berth.Offset(0.1));
            Assert.AreEqual((Entity.Null, false), StationBerth.At(_manager, _ship, default));
        }

        [Test]
        public void ALoadedGroundedArrivalSellsEvenWhenAnotherShipIsAtTheBerth()
        {
            var berth = Berth();
            Equip(ShipBlueprintTests.Mochi(), berth);
            _ship = Equip(ShipBlueprintTests.Mochi(), berth);
            // After a continued flight ends, the grounded ship has cargo but no active order.
            _manager.AddComponent<Grounded>(_ship);
            var order = Order();
            order.LastSale = new CargoSale { Number = 1, Buyer = _buyer };
            _manager.SetComponentData(_ship, order);
            _manager.SetComponentData(_ship, new ShipCargo { Count = 5, Capacity = 24 });

            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 10);
            Assert.AreEqual((2, _buyer, 65L), (Order().LastSale.Number, Order().LastSale.Buyer, Cash));
            Assert.AreEqual(0, _manager.GetComponentData<ShipCargo>(_ship).Count);
            Assert.AreEqual(0, _manager.GetComponentData<OrbitTransfer>(_ship).Remaining);
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
        }

        [Test]
        public void SaleLeavesAReceiptAndTheShipInItsBerthUntilTheNextOrder()
        {
            Moor(ShipBlueprintTests.Mochi());
            var sale = Order().LastSale;
            Assert.AreEqual(1, sale.Number);
            Assert.AreEqual(20, sale.Cells);
            Assert.AreEqual(260, sale.Paid);
            Assert.AreEqual(260, Cash);
            Assert.IsTrue(Order().Berthed);
            CollectionTests.SolarTick(_world, 500);
            Assert.IsTrue(Order().Berthed, "The ship keeps pace with the station");

            var station = _manager.GetComponentData<GarbageSpawnControl>(_buyer).Station;
            _manager.SetEnabled(station, false);
            CollectionTests.SolarTick(_world, 1);
            Assert.IsFalse(Order().Berthed, "Nobody is there to refit the ship");
            _manager.SetEnabled(station, true);
            CollectionTests.SolarTick(_world, 1);
            Assert.IsTrue(Order().Berthed);

            _manager.SetComponentData(_ship, new CollectRequest { Pending = true });
            Assert.IsFalse(RefitBay.TryOpen(_manager, _ship), "An accepted order comes first");
            CollectionTests.SolarTick(_world, 1);
            Assert.IsFalse(Order().Berthed);
            Assert.IsFalse(RefitBay.TryOpen(_manager, _ship));
            Assert.AreEqual(1, Order().LastSale.Number);
        }

        [Test]
        public void LargerRefitWaitsAndSellsInItsOwnBerth()
        {
            Moor(ShipBlueprintTests.Mochi());
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
            var larger = ShipBlueprintTests.Mochi();
            larger.Name = "Wide Mochi";
            // A ship that reaches one unit farther than any before waits one unit farther ahead of the station.
            Assert.IsTrue(Ask(larger, StationBerth.SnugReach + 1));
            RefitBay.Close(_manager);
            var ahead = _manager.GetComponentData<Orbiter>(_ship).CurrentAngle - Berth().CurrentAngle;
            Assert.AreEqual(1 / Berth().Radius, math.atan2(math.sin(ahead), math.cos(ahead)), 1e-9, "Moved while the flight stood still");
            CollectionTests.SolarTick(_world, 1);
            Assert.IsTrue(Order().Berthed, "Waiting for its next order");
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship), "And for the next refit");
            RefitBay.Close(_manager);

            _manager.SetComponentData(_ship, new ShipCargo { Count = 5, Capacity = 24 });
            Fly(OrderAction.Sell);
            Assert.AreEqual(2, Order().LastSale.Number);
            Assert.IsTrue(StationBerth.InFormation(_manager.GetComponentData<Orbiter>(_ship), Berth(StationBerth.SnugReach + 1)));
            Assert.IsTrue(Order().Berthed);
        }

        [Test]
        public void RefitPaysTheDifferenceOnceAndKeepsEverythingElse()
        {
            Moor(ShipBlueprintTests.Mochi());
            SetFuel(0.06);
            SetCharge(100);
            SetPanels(3);
            var orbit = _manager.GetComponentData<Orbiter>(_ship);
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
            Assert.IsFalse(RefitBay.TryOpen(_manager, _ship), "One visit at a time");

            var larger = ShipBlueprintTests.Mochi("hold.large");
            larger.Name = "Big Mochi";
            Assert.IsTrue(Ask(larger));
            Assert.AreEqual(110, Cash, "$250 hold less the $100 one it replaces");
            ShipBlueprintTests.AssertFliesLike(ShipBlueprintTests.Derive(larger), _manager, _ship);
            Assert.AreEqual("Big Mochi", _manager.GetComponentData<ShipName>(_ship).Value.ToString());
            Assert.AreEqual(0.06, _manager.GetComponentData<ShipFuel>(_ship).Remaining, 1e-9);
            Assert.AreEqual(100, _manager.GetComponentData<ShipEnergy>(_ship).Remaining);
            Assert.AreEqual(3, _manager.GetComponentData<ShipEnergy>(_ship).OpenSeconds, "The panels stay half open");
            Assert.AreEqual(orbit.CurrentAngle, _manager.GetComponentData<Orbiter>(_ship).CurrentAngle);
            Assert.AreEqual(260, Order().LastSale.Paid);
            Assert.AreEqual(JsonUtility.ToJson(larger),
                JsonUtility.ToJson(ShipDesign.Read(_manager, _ship, "Big Mochi")));
            Assert.AreEqual(1, _manager.GetComponentData<LastRefit>(_ship).Sale, "The sale before it is done with");

            _world.GetExistingSystem<LedgerSystem>().Update(_world.Unmanaged);
            Assert.AreEqual(110, Cash, "An answered request is not charged again");
            Assert.IsFalse(Ask(ShipBlueprintTests.Mochi()), "Each visit pays for one design");
            Assert.AreEqual(110, Cash);
            RefitBay.Close(_manager);
            CollectionTests.SolarTick(_world, 1);
            Assert.IsTrue(Order().Berthed);
        }

        [Test]
        public void RefusedRefitsChangeNothing()
        {
            Moor(ShipBlueprintTests.Mochi());
            var larger = ShipBlueprintTests.Mochi("hold.large");
            AssertRefused(larger, "The bay is closed");
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));

            Cash = 149;
            AssertRefused(larger, "One dollar short");
            Cash = -1;
            AssertRefused(larger, "Nothing is built on debt");
            Cash = 260;
            var incomplete = ShipBlueprintTests.Mochi();
            incomplete.Parts.RemoveAll(part => part.Id == "collector.scoop");
            AssertRefused(incomplete, "No collector");
            _manager.SetComponentData(_ship, new ShipCargo { Count = 25, Capacity = 40 });
            AssertRefused(ShipBlueprintTests.Mochi(), "The load would not fit");
            _manager.SetComponentData(_ship, new ShipCargo { Capacity = 24 });
            SetFuel(0.001);
            AssertRefused(larger, "The ship could never leave");
            SetFuel(0.06);
            SetCharge(0);
            AssertRefused(larger, "No power");
            SetCharge(100);

            Cash = 150;
            Assert.IsTrue(Ask(larger), "The last dollar may be spent");
            Assert.AreEqual(0, Cash);
        }

        [Test]
        public void ARefitThatCostsNothingNeedsNoMoney()
        {
            Moor(ShipBlueprintTests.Mochi());
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
            Cash = -50;
            Assert.IsTrue(Ask(ShipBlueprintTests.Mochi()));
            Assert.AreEqual(-50, Cash);
        }

        [TestCase(100, 80, 0)]
        [TestCase(100, 200, 0)]
        [TestCase(-50, 80, 0)]
        [TestCase(-50, 101, 51)]
        [TestCase(0, 101, 1)]
        [TestCase(5, 101, -4)]
        public void OnlyWhatCostsSomethingCanBeTooDear(long cash, int price, long over)
        {
            var budget = new YardBudget(cash, 100);
            Assert.AreEqual(over > 0, budget.Over(price) > 0);
            if (over > 0)
            {
                Assert.AreEqual(over, budget.Over(price));
            }
        }

        // Nothing here waits for the next collection tick, so the last one still says that the ship is berthed.
        [TestCase("station offline")]
        [TestCase("ship adrift")]
        [TestCase("planet gone")]
        [TestCase("planet disabled")]
        [TestCase("parent disabled")]
        [TestCase("ship without a planet")]
        public void BerthIsCheckedAgainAtTheMomentOfPayment(string change)
        {
            var parent = CollectionTests.CreateBody(_manager, 0);
            _manager.AddComponentData(_body, new Orbiter(5));
            _manager.AddComponentData(_body, new OrbiterPoint(parent));
            Moor(ShipBlueprintTests.Mochi());
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
            switch (change)
            {
                case "station offline":
                    _manager.SetEnabled(_manager.GetComponentData<GarbageSpawnControl>(_buyer).Station, false);
                    break;
                case "ship adrift":
                    var orbit = _manager.GetComponentData<Orbiter>(_ship);
                    orbit.CurrentAngle += 0.01;
                    _manager.SetComponentData(_ship, orbit);
                    break;
                case "planet disabled":
                    _manager.SetEnabled(_body, false);
                    break;
                case "parent disabled":
                    _manager.SetEnabled(parent, false);
                    break;
                case "ship without a planet":
                    _manager.RemoveComponent<OrbiterPoint>(_ship);
                    break;
                default:
                    _manager.RemoveComponent<Orbitable>(_body);
                    break;
            }
            Assert.IsTrue(Order().Berthed);
            AssertRefused(ShipBlueprintTests.Mochi("hold.large"), change);
            RefitBay.Close(_manager);
            Assert.IsFalse(RefitBay.TryOpen(_manager, _ship), change);
        }

        [Test]
        public void TradingPartsBackAndForthNeverMakesCashOrFuel()
        {
            var twoTanks = ShipBlueprintTests.Mochi();
            twoTanks.Parts.Add(new ShipPart
            {
                Id = "tank.standard", Position = new Vector3(-1.25f, -0.2f, 1.55f), Rotation = Quaternion.identity
            });
            Moor(twoTanks);
            SetFuel(0.12);
            var cash = Cash;
            for (var i = 0; i < 3; i++)
            {
                Visit(ShipBlueprintTests.Mochi());
                Assert.AreEqual(0.06, _manager.GetComponentData<ShipFuel>(_ship).Remaining, 1e-9);
                Assert.AreEqual(cash, Cash, "Removed parts are never bought back");
                Cash += 150;
                Visit(twoTanks);
                Assert.AreEqual(0.12, _manager.GetComponentData<ShipFuel>(_ship).Remaining, 1e-9);
                Assert.AreEqual(cash, Cash);
            }
        }

        [Test]
        public void MovingPartsIsFree()
        {
            Moor(ShipBlueprintTests.Mochi());
            var moved = ShipBlueprintTests.Mochi();
            moved.Parts[1].Position += Vector3.left * 0.3f;
            Visit(moved);
            Assert.AreEqual(260, Cash);
            Assert.AreEqual(moved.Parts[1].Position,
                ShipDesign.Read(_manager, _ship, "Mochi").Parts[1].Position);
        }

        [Test]
        public void JoinsAreFreeAndStayWithTheShip()
        {
            Moor(ShipBlueprintTests.Mochi());
            var mixed = ShipBlueprintTests.Mochi();
            mixed.Parts[1].Join = ClayJoin.Hard;
            mixed.Join = ClayJoin.Hard;
            // The two boosters are copies of each other.
            mixed.Parts[1].Group = mixed.Parts[2].Group = 1;
            Visit(mixed);
            Assert.AreEqual(260, Cash);
            Assert.AreEqual(JsonUtility.ToJson(mixed), JsonUtility.ToJson(ShipDesign.Read(_manager, _ship, "Mochi")));
        }

        [Test]
        public void OpenBayStopsTheWorldAndKeepsTheChosenSpeed()
        {
            Moor(ShipBlueprintTests.Mochi());
            using var clock = _manager.CreateEntityQuery(typeof(GameDynamics));
            clock.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 120;
            CollectionTests.SolarTick(_world, 0.01f);
            var now = clock.GetSingleton<GameDynamics>().ElapsedTime;
            var orbit = _manager.GetComponentData<Orbiter>(_ship).CurrentAngle;
            var charge = _manager.GetComponentData<ShipEnergy>(_ship).Remaining;
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
            for (var i = 0; i < 5; i++)
            {
                CollectionTests.SolarTick(_world, 60);
            }
            Assert.AreEqual(now, clock.GetSingleton<GameDynamics>().ElapsedTime);
            Assert.AreEqual(orbit, _manager.GetComponentData<Orbiter>(_ship).CurrentAngle);
            Assert.AreEqual(charge, _manager.GetComponentData<ShipEnergy>(_ship).Remaining);
            Assert.IsTrue(Order().Berthed);
            RefitBay.Close(_manager);
            CollectionTests.SolarTick(_world, 0.01f);
            Assert.AreEqual(120, clock.GetSingleton<GameDynamics>().Speed);
            Assert.AreEqual(now + 1.2, clock.GetSingleton<GameDynamics>().ElapsedTime, 1e-4);

            // A new game must not start frozen.
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
            ShipLaunch.Request(_manager, default);
            using var bays = _manager.CreateEntityQuery(typeof(RefitBay));
            Assert.IsTrue(bays.IsEmpty);
        }

        [Test]
        public void ShipWithoutADesignCannotBeRefitted()
        {
            Moor(ShipBlueprintTests.Mochi());
            _manager.RemoveComponent<ShipDesign>(_ship);
            Assert.IsTrue(Order().Berthed);
            Assert.IsFalse(RefitBay.TryOpen(_manager, _ship));
        }

        // Same start and the same fifteen pockets. Both upgrades have to beat the ship they replace.
        [Test]
        public void LargerHoldSavesSalesAndMoreFuelSavesStops()
        {
            var spare = ShipBlueprintTests.Mochi();
            spare.Parts.Add(new ShipPart
            {
                Id = "tank.standard", Position = new Vector3(-1.25f, -0.2f, 1.55f), Rotation = Quaternion.identity
            });
            var plain = Work(null);
            var hold = Work(ShipBlueprintTests.Mochi("hold.large"));
            var tank = Work(spare);
            Debug.Log($"Refuels, sales and seconds for the same 300 cells: unchanged {plain}, large hold {hold}, second tank {tank}");
            Assert.Less(hold.sales, plain.sales);
            Assert.AreEqual(plain.sales, tank.sales);
            Assert.Less(tank.refuels, plain.refuels);
            Assert.Less(hold.seconds, plain.seconds);
            Assert.Less(tank.seconds, plain.seconds);
        }

        private (int refuels, int sales, double seconds) Work(ShipBlueprint refit)
        {
            TearDown();
            SetUp();
            Moor(ShipBlueprintTests.Mochi());
            SetFuel(0.075);
            if (refit != null)
            {
                Visit(refit);
            }
            var capacity = _manager.GetComponentData<ShipCargo>(_ship).Capacity;
            var trips = new List<(int cells, OrderAction action)>();
            var aboard = 0;
            for (var pocket = 0; pocket < 15; pocket++)
            {
                // Each pocket offers twenty cells. Sell when the next one would not fit.
                aboard += 20;
                trips.Add((aboard, OrderAction.Collect));
                if (aboard + 20 > capacity)
                {
                    trips.Add((0, OrderAction.Sell));
                    aboard = 0;
                }
            }
            var refuels = 0;
            using var clock = _manager.CreateEntityQuery(typeof(GameDynamics));
            var start = clock.GetSingleton<GameDynamics>().ElapsedTime;
            foreach (var (cells, action) in trips)
            {
                refuels += Fly(action);
                _manager.SetComponentData(_ship, new ShipCargo { Count = cells, Capacity = capacity });
            }
            return (refuels, Order().LastSale.Number - 1,
                math.round(clock.GetSingleton<GameDynamics>().ElapsedTime - start));
        }

        // Refuels first where that is needed, and tells how often it was.
        private int Fly(OrderAction action)
        {
            for (var refuels = 0; refuels < 3; refuels++)
            {
                var order = CollectionTests.Possible(_manager, _ship, action);
                _manager.SetComponentData(_ship, new CollectRequest { Pending = true, Action = order });
                CollectionTests.SolarTick(_world, 5);
                for (var i = 0; i < 4000 && Order().Phase != CollectionPhase.Idle; i++)
                {
                    CollectionTests.SolarTick(_world, 5);
                    _world.GetExistingSystem<GarbageSpawnSystem>().Update(_world.Unmanaged);
                }
                Assert.AreEqual(CollectionPhase.Idle, Order().Phase, "The trip never ended");
                if (order == action)
                {
                    return refuels;
                }
            }
            Assert.Fail($"No way to {action}");
            return 0;
        }

        // Puts the ship in the buyer's berth with twenty cells and sells them.
        private void Moor(ShipBlueprint design)
        {
            _ship = Equip(design, Berth());
            _manager.SetComponentData(_ship, new ShipCargo
            {
                Count = 20, Capacity = ShipBlueprintTests.Derive(design).CargoCapacity
            });
            _manager.SetComponentData(_ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            CollectionTests.SolarTick(_world, 1);
            CollectionTests.SolarTick(_world, 10);
            Assert.AreEqual(1, Order().LastSale.Number);
        }

        private Entity Equip(ShipBlueprint design, Orbiter orbit)
        {
            var ship = CollectionTests.RequestShip(_manager, _body, orbit);
            var specs = ShipBlueprintTests.Derive(design);
            specs.Outfit(_manager, ship, design.Name);
            ShipDesign.Store(_manager, ship, design, specs.Price);
            return ship;
        }

        private Orbiter Berth(float reach = 0)
        {
            var station = _manager.GetComponentData<GarbageSpawnControl>(_buyer).Station;
            return _manager.GetComponentData<CargoBuyer>(station).Berth(_manager.GetComponentData<Orbiter>(_buyer), reach);
        }

        private void Visit(ShipBlueprint design)
        {
            Assert.IsTrue(RefitBay.TryOpen(_manager, _ship));
            Assert.IsTrue(Ask(design));
            RefitBay.Close(_manager);
            CollectionTests.SolarTick(_world, 0.01f);
        }

        private bool Ask(ShipBlueprint design, float reach = 0)
        {
            design.TryDerive(ShipBlueprintTests.Catalog(), out var specs, out _);
            var request = ShipRefit.Request(_manager, new ShipRefit
            {
                Ship = _ship, Name = ShipName.From(design.Name), Specs = specs
            });
            ShipDesign.Store(_manager, request, design, specs.Price, reach);
            _world.GetOrCreateSystem<LedgerSystem>().Update(_world.Unmanaged);
            var answer = _manager.GetComponentData<ShipRefit>(request);
            Assert.AreNotEqual(answer.Accepted, answer.Refused);
            return answer.Accepted;
        }

        private void AssertRefused(ShipBlueprint design, string reason)
        {
            var cash = Cash;
            var fuel = _manager.GetComponentData<ShipFuel>(_ship).Remaining;
            var cargo = _manager.GetComponentData<ShipCargo>(_ship);
            Assert.IsFalse(Ask(design), reason);
            Assert.AreEqual(cash, Cash, reason);
            Assert.AreEqual(fuel, _manager.GetComponentData<ShipFuel>(_ship).Remaining, reason);
            Assert.AreEqual(cargo, _manager.GetComponentData<ShipCargo>(_ship), reason);
            Assert.AreEqual(JsonUtility.ToJson(ShipBlueprintTests.Mochi()),
                JsonUtility.ToJson(ShipDesign.Read(_manager, _ship, "Mochi")), reason);
            Assert.IsFalse(_manager.HasComponent<LastRefit>(_ship), reason);
        }

        private Collector Order()
        {
            return _manager.GetComponentData<Collector>(_ship);
        }

        private long Cash
        {
            get => CollectionTests.Cash(_manager);
            set
            {
                using var query = _manager.CreateEntityQuery(typeof(GameResources));
                query.SetSingleton(new GameResources { Cash = value });
            }
        }

        private void SetFuel(double remaining)
        {
            var fuel = _manager.GetComponentData<ShipFuel>(_ship);
            fuel.Remaining = remaining;
            _manager.SetComponentData(_ship, fuel);
        }

        private void SetPanels(double openSeconds)
        {
            var energy = _manager.GetComponentData<ShipEnergy>(_ship);
            energy.OpenSeconds = openSeconds;
            _manager.SetComponentData(_ship, energy);
        }

        private void SetCharge(double remaining)
        {
            var energy = _manager.GetComponentData<ShipEnergy>(_ship);
            energy.Remaining = remaining;
            _manager.SetComponentData(_ship, energy);
        }
    }
}
