using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Tests.Garbage
{
    public class CollectionTests
    {
        // So heavy that fuel and cargo make no difference to it: a unit of fuel is a unit of speed, within a millionth.
        // For tests about routes rather than weight.
        internal static readonly ShipWeight Immense = new() { Dry = 1e6, PerFuel = 1, Exhaust = 1e6, Rated = 1e6 };

        [TestCase(OrderAction.Collect, true, false, 0, 1, OrderBlock.None)]
        [TestCase(OrderAction.Collect, true, false, 3, 1, OrderBlock.HoldFull)]
        [TestCase(OrderAction.Sell, true, false, 0, 1, OrderBlock.Empty)]
        [TestCase(OrderAction.Sell, true, false, 3, 1, OrderBlock.None)]
        [TestCase(OrderAction.Refuel, true, false, 3, 1, OrderBlock.TankFull)]
        [TestCase(OrderAction.Refuel, true, false, 3, 0.9, OrderBlock.None)]
        [TestCase(OrderAction.Refit, true, false, 0, 1, OrderBlock.None)]
        [TestCase(OrderAction.Collect, true, true, 0, 1, OrderBlock.Busy)]
        [TestCase(OrderAction.Collect, false, false, 0, 1, OrderBlock.NoEnergy)]
        [TestCase(OrderAction.Sell, false, false, 0, 1, OrderBlock.NoEnergy)]
        [TestCase(OrderAction.Refuel, false, false, 0, 1, OrderBlock.NoEnergy)]
        [TestCase(OrderAction.Refit, false, false, 0, 1, OrderBlock.NoEnergy)]
        public void IdleOrderAdmission(object action, bool powered, bool pending, int cells, double fuel, object block)
        {
            Assert.AreEqual((OrderBlock)block, CollectRequest.Check((OrderAction)action, true, powered,
                new ShipCargo { Count = cells, Capacity = 3 }, new ShipFuel(1) { Remaining = fuel }, pending, empty: !powered));
        }

        [Test]
        public void OnlyAnIdleShipOrOneAtItsPocketIsFree([Values] CollectionPhase phase, [Values] bool placed)
        {
            var (here, there) = (new Entity { Index = 1 }, new Entity { Index = 2 });
            var ship = new Collector { Phase = phase, Target = placed ? here : Entity.Null };
            var idle = phase == CollectionPhase.Idle;
            var leaves = idle || (placed && phase is CollectionPhase.Collecting or CollectionPhase.WaitingForDebris or CollectionPhase.PausedPickup);
            foreach (var action in new[] { OrderAction.Sell, OrderAction.Refuel })
            {
                Assert.AreEqual(leaves, ship.Takes(action, Entity.Null));
                Assert.AreEqual(leaves, ship.Takes(action, here), "What else the station does");
            }
            Assert.AreEqual(leaves, ship.Takes(OrderAction.Collect, there));
            Assert.AreEqual(idle, ship.Takes(OrderAction.Collect, here), "It is at that already");
            Assert.AreEqual(idle, ship.Takes(OrderAction.Collect, Entity.Null));
            Assert.AreEqual(idle ? OrderBlock.None : OrderBlock.Busy, CollectRequest.Check(OrderAction.Collect,
                ship.Takes(OrderAction.Collect, here), true, new ShipCargo { Capacity = 3 }, new ShipFuel(1), false, empty: false));
        }

        [Test]
        public void ABuyerOrderDistinguishesTheBurnFromTheWaitForPower()
        {
            var cargo = new ShipCargo { Count = 1, Capacity = 3 };
            var burning = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(26, 0.6), 59721);
            Assert.IsTrue(burning.Burning && burning.Remaining > 0);
            var coasting = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(44, 0.6), 59721, 8, 3);
            Assert.IsTrue(coasting.Coasting && coasting.Remaining > 0);
            Assert.AreEqual(OrderBlock.Busy, Block(burning));
            Assert.AreEqual(OrderBlock.NoEnergy, Block(coasting));
            Assert.AreEqual(OrderBlock.NoEnergy, Block(default));

            OrderBlock Block(OrbitTransfer flight)
            {
                return CollectRequest.Check(OrderAction.Sell, false, false, cargo, new ShipFuel(1), false,
                    FleetShip.Empty(false, flight));
            }
        }

        [Test]
        public void AFullShipStaysAtItsPocket()
        {
            using var world = new Unity.Entities.World("Full hold");
            var manager = world.EntityManager;
            var body = CreateRing(world, 4);
            AddBuyer(manager, body);
            var ship = StartSmallHold(manager, body, manager.GetBuffer<OrbitalAreaBufferEntry>(body)[0].Entity);
            SolarTick(world, 7.25f);
            Assert.AreEqual(1, Load(manager, ship));
            for (var i = 0; i < 20; i++)
            {
                SolarTick(world, 30);
            }
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual((2, CollectionPhase.Idle, Entity.Null), (Load(manager, ship), order.Phase, order.Target));
            Assert.AreEqual((0L, 0d), (Cash(manager), manager.GetComponentData<OrbitTransfer>(ship).Remaining));
        }

        [TestCase("hold.standard", 24)]
        [TestCase("hold.large", 30)]
        public void BlueprintHoldDecidesHowMuchOneTripCollects(string hold, int expected)
        {
            using var world = new Unity.Entities.World("Blueprint trip");
            var manager = world.EntityManager;
            var body = CreateRing(world, 30);
            AddBuyer(manager, body);
            var pocket = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[0].Entity;
            var ship = StartSmallHold(manager, body, pocket);
            var blueprint = ShipBlueprintTests.Mochi(hold);
            ShipBlueprintTests.Derive(blueprint).Outfit(manager, ship, blueprint.Name);
            // Let all thirty cells settle before placing the order.
            SolarTick(world, 60);
            Assert.AreEqual(0, Load(manager, ship));
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            var most = 0;
            for (var i = 0; i < 25; i++)
            {
                SolarTick(world, 1);
                most = math.max(most, Load(manager, ship));
            }
            Assert.AreEqual(expected, most);
            Assert.AreEqual(expected == 24 ? CollectionPhase.Idle : CollectionPhase.WaitingForDebris,
                manager.GetComponentData<Collector>(ship).Phase, "The large hold still has room after all thirty cells");
        }

        [Test]
        public void CargoStaysAboardWhenTheBuyerClosesAndIsPaidOnceForTheNextOrder()
        {
            using var world = new Unity.Entities.World("Unavailable market");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var buyer = AddBuyer(manager, body);
            var station = manager.GetComponentData<GarbageSpawnControl>(buyer).Station;
            manager.GetBuffer<GarbageInstanceEntry>(buyer).Clear();
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            var ship = RequestShip(manager, body, new Orbiter(26, 0.88));
            manager.SetComponentData(ship, new ShipCargo { Count = 5, Capacity = 7 });
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            SolarTick(world, 1);
            Assert.AreEqual(CollectionPhase.FlyingToBuyer, manager.GetComponentData<Collector>(ship).Phase);
            manager.SetEnabled(station, false);
            Arrive(world, ship);
            SolarTick(world, 1);
            manager.SetEnabled(station, true);
            SolarTick(world, 60);
            Assert.AreEqual((CollectionPhase.Idle, 5, 0L), (manager.GetComponentData<Collector>(ship).Phase, Load(manager, ship), Cash(manager)));
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            SolarTick(world, 1);
            SolarTick(world, 1);
            Assert.AreEqual(65, Cash(manager));
            Assert.AreEqual(0, Load(manager, ship));
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            SolarTick(world, 1);
            Assert.AreEqual(65, Cash(manager));
            Assert.AreEqual(CollectionPhase.Idle, manager.GetComponentData<Collector>(ship).Phase);
        }

        [Test]
        public void SaleWaitsForPowerAndStowAtBuyer()
        {
            using var world = new Unity.Entities.World("Buyer berth");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var anchor = AddBuyer(manager, body);
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var berth = manager.GetComponentData<CargoBuyer>(station).Berth(manager.GetComponentData<Orbiter>(anchor));
            var ship = RequestShip(manager, body, berth);
            manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8) { Remaining = 0 });
            manager.SetComponentData(ship, new ShipCargo { Count = 2, Capacity = 6 });
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            SolarTick(world, 1);
            Assert.AreEqual(CollectionPhase.Idle, manager.GetComponentData<Collector>(ship).Phase);
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            SolarTick(world, 5);
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            SolarTick(world, 1);
            SolarTick(world, 7);
            Assert.AreEqual(0, Cash(manager));
            Assert.AreEqual(2, Load(manager, ship));
            SolarTick(world, 1);
            Assert.AreEqual(0, manager.GetComponentData<ShipEnergy>(ship).Deployment);
            Assert.AreEqual(26, Cash(manager));
            Assert.AreEqual(0, Load(manager, ship));
        }

        private static Entity StartSmallHold(EntityManager manager, Entity body, Entity pocket)
        {
            var orbit = manager.GetComponentData<Orbiter>(pocket);
            var angle = orbit.CurrentAngle + manager.GetComponentData<GarbagePatch>(pocket).PocketAngle;
            var ship = RequestShip(manager, body, new Orbiter(orbit.Radius, angle));
            manager.SetComponentData(ship, new ShipCargo { Capacity = 2 });
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            return ship;
        }

        internal static Entity AddBuyer(EntityManager manager, Entity body, int slot = 16)
        {
            var anchor = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[slot].Entity;
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            manager.AddComponentData(station, new CargoBuyer { Price = 13, DockDistance = 3.5f });
            return anchor;
        }

        private static void Arrive(Unity.Entities.World world, Entity ship)
        {
            var remaining = world.EntityManager.GetComponentData<OrbitTransfer>(ship).Remaining;
            Assert.Greater(remaining, 0);
            SolarTick(world, (float)remaining + 1);
        }

        [Test]
        public void PanelsCloseBeforeAnInPlacePickupAndReopenAfterTheLastCell()
        {
            using var world = new Unity.Entities.World("Fold in formation");
            var manager = world.EntityManager;
            world.CreateSystem<GameInitializer>();
            world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var body = CreateBody(manager, 0);
            var patch = SetUpStation(manager, body,
                new GarbagePatchesSpawnerConfiguration(2, Vector2.one * 20, Vector2Int.one, 2));
            manager.AddComponentData(patch, new OrbiterPoint(body));
            manager.AddComponentData(patch, LocalTransform.Identity);
            var ship = SetUpShip(manager, body, patch);
            manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 3) { Remaining = 40 });
            manager.SetComponentData(ship, new ShipCargo { Capacity = 2 });
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            world.CreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            ShipEnergy Battery() => manager.GetComponentData<ShipEnergy>(ship);
            SolarTick(world, 10);
            var before = Battery().Remaining;
            SolarTick(world, 1.5f);
            Assert.AreEqual(0.5f, Battery().Deployment);
            Assert.AreEqual(0, Load(manager, ship));
            SolarTick(world, 1.5f);
            Assert.AreEqual(0, Battery().Deployment);
            Assert.AreEqual(1, Load(manager, ship));
            SolarTick(world, 1);
            Assert.AreEqual(2, Load(manager, ship));
            Assert.AreEqual(before, Battery().Remaining);
            SolarTick(world, 4);
            Assert.AreEqual(1, Battery().Deployment);
            Assert.AreEqual(before + 2, Battery().Remaining, 1e-5);
        }

        [Test]
        public void InterruptedPickupCoastsForPowerAndStowsAgainBeforeResuming()
        {
            using var world = new Unity.Entities.World("Pickup recovery");
            var manager = world.EntityManager;
            var (_, ship) = StartPickup(world);
            manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 3) { Remaining = 0 });
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            SolarTick(world, 1);
            Assert.AreEqual(1, manager.GetComponentData<ShipEnergy>(ship).Deployment);
            Assert.AreEqual(CollectionPhase.PausedPickup, manager.GetComponentData<Collector>(ship).Phase);
            SolarTick(world, 2);
            Assert.AreEqual(1, Load(manager, ship));
            SolarTick(world, 2.6f);
            Assert.AreEqual(0, manager.GetComponentData<ShipEnergy>(ship).Deployment);
            Assert.AreEqual(CollectionPhase.Collecting, manager.GetComponentData<Collector>(ship).Phase);
            Assert.AreEqual(2, Load(manager, ship));
        }

        [TestCase(1)]
        [TestCase(4)]
        public void RefuelingWaitsForTheFoldAndCannotChargeInSunlight(int steps)
        {
            using var world = new Unity.Entities.World("Fold at depot");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var anchor = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[8].Entity;
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var dock = manager.GetComponentData<FuelDepot>(station).Berth(manager.GetComponentData<Orbiter>(anchor));
            var ship = RequestShip(manager, body, dock);
            manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0 });
            manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8) { Remaining = 60 });
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Refuel });
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            SolarTick(world, 1);
            SolarTick(world, 4);
            Assert.AreEqual(0.5f, manager.GetComponentData<ShipEnergy>(ship).Deployment);
            Assert.AreEqual(0, manager.GetComponentData<ShipFuel>(ship).Remaining);
            SolarTick(world, 6);
            Assert.AreEqual(CollectionPhase.Refueling, manager.GetComponentData<Collector>(ship).Phase);
            Assert.AreEqual(0, manager.GetComponentData<ShipEnergy>(ship).Deployment);
            Assert.AreEqual(62, manager.GetComponentData<ShipEnergy>(ship).Remaining);
            Assert.AreEqual(2 * 0.15 / 120, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-8, "It pumps once the wings are folded");
            Assert.AreEqual(118 * 0.15 / 120, manager.GetComponentData<Collector>(ship).Refill.Due, 1e-8);

            var battery = manager.GetComponentData<ShipEnergy>(ship);
            battery.Remaining = 0.25;
            manager.SetComponentData(ship, battery);
            using var lights = manager.CreateEntityQuery(typeof(Sunlight));
            var sun = lights.GetSingletonEntity();
            manager.SetEnabled(sun, false);
            for (var i = 0; i < steps; i++)
            {
                SolarTick(world, 1f / steps);
            }
            Assert.AreEqual(CollectionPhase.PausedRefill, manager.GetComponentData<Collector>(ship).Phase);
            Assert.AreEqual(0.75 / 8, manager.GetComponentData<ShipEnergy>(ship).Deployment, 1e-6);
            Assert.AreEqual(2.25 * 0.15 / 120, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-8);
            manager.SetEnabled(sun, true);
            SolarTick(world, 8);
            Assert.AreEqual(1.5, manager.GetComponentData<ShipEnergy>(ship).Remaining, 1e-6);
            SolarTick(world, 12);
            Assert.AreEqual(CollectionPhase.Refueling, manager.GetComponentData<Collector>(ship).Phase);
            Assert.AreEqual(3 * 0.15 / 120, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-8);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Energy_RefillUsesPoweredSecondsAcrossSunriseAndSunset(bool sunrise)
        {
            var coarse = RefillAcrossBoundary(sunrise, 1);
            var fine = RefillAcrossBoundary(sunrise, 16);
            Assert.AreEqual(fine.charge, coarse.charge, 0.001);
            Assert.AreEqual(fine.fuel, coarse.fuel, 0.00001);
            // After sunrise the empty ship coasts for half a second to recover one unit.
            var powered = sunrise ? 3 : 1.5;
            Assert.AreEqual(0.15 * powered / 120, coarse.fuel, 0.00001);
        }

        private static (double fuel, double charge) RefillAcrossBoundary(bool sunrise, int steps)
        {
            using var world = new Unity.Entities.World("Refill across eclipse boundary");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var anchor = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[8].Entity;
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var dock = manager.GetComponentData<FuelDepot>(station).Berth(manager.GetComponentData<Orbiter>(anchor));
            var ship = RequestShip(manager, body, dock);
            manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0 });
            manager.SetComponentData(ship, new ShipEnergy(1, 2, 1) { Remaining = sunrise ? 0 : 1, Sunlit = !sunrise });
            manager.SetComponentData(ship, new Collector
            {
                Target = anchor, Action = OrderAction.Refuel, Phase = CollectionPhase.Refueling, Refill = { Due = 0.15 }
            });
            CrossShadow(world, body, dock, sunrise, steps);
            return (manager.GetComponentData<ShipFuel>(ship).Remaining, manager.GetComponentData<ShipEnergy>(ship).Remaining);
        }

        [TestCase(false, 2)]
        [TestCase(true, 4)]
        public void Energy_PickupCadenceCountsOnlyPoweredTime(bool sunrise, int expected)
        {
            foreach (var steps in new[] { 1, 16 })
            {
                using var world = new Unity.Entities.World("Pickup across eclipse boundary");
                var manager = world.EntityManager;
                var (body, ship) = StartPickup(world);
                manager.SetComponentData(ship, new ShipEnergy(1, 2, 1) { Remaining = sunrise ? 0 : 1 });
                CrossShadow(world, body, manager.GetComponentData<Orbiter>(ship), sunrise, steps);
                Assert.AreEqual(expected, Load(manager, ship));
            }
        }

        // In four seconds the ship works for a quarter, is dark and charges for three, and works again. The cells settle in between.
        [TestCase(1)]
        [TestCase(16)]
        public void Energy_CellsThatSettleInABlackoutWaitForWorkAtAnyStep(int steps)
        {
            using var world = new Unity.Entities.World("Work, blackout and work");
            var manager = world.EntityManager;
            var (body, ship) = StartPickup(world);
            manager.SetComponentData(ship, new ShipEnergy(1, 2, 1) { Remaining = 0.25 });
            var order = manager.GetComponentData<Collector>(ship);
            order.PickupIn = 0;
            order.SecondsPerPiece = 1.2f;
            manager.SetComponentData(ship, order);
            var pieces = manager.GetBuffer<GarbageInstanceEntry>(order.Target);
            pieces.Clear();
            for (var i = 0; i < 6; i++)
            {
                pieces.Add(new GarbageInstanceEntry(Entity.Null, GameWorld.Get<GameDynamics>(manager).ElapsedTime + 0.5));
            }
            CrossShadow(world, body, manager.GetComponentData<Orbiter>(ship), true, steps);
            // Taken after 1, 2.2 and 3.4 seconds.
            Assert.AreEqual(3, manager.GetBuffer<GarbageInstanceEntry>(order.Target).Length);
            Assert.AreEqual(0.6, manager.GetComponentData<Collector>(ship).PickupIn, 0.01);
        }

        // Dark until 1, light until 2.5, dark until 5, light until 8. A battery that lasts a second in the dark has the ship work
        // until 0.25, from 1.5 to 3.5 and from 5.5 on.
        [TestCase(1)]
        [TestCase(8)]
        [TestCase(64)]
        public void Energy_TwoBlackoutsInOneStepLeaveThreeStretchesOfWork(int steps)
        {
            using var world = new Unity.Entities.World("Two blackouts");
            var manager = world.EntityManager;
            var (_, ship) = StartPickup(world);
            manager.SetComponentData(ship, new ShipEnergy(1, 2, 1) { Remaining = 0.25 });
            var order = manager.GetComponentData<Collector>(ship);
            order.PickupIn = 0;
            order.SecondsPerPiece = 0.8f;
            manager.SetComponentData(ship, order);
            var orbit = manager.GetComponentData<Orbiter>(ship);
            // Straight above the middle of the way, so that the ship crosses both shadows at a right angle.
            var sun = 50 * At(2.5);
            manager.AddComponentData(Body(sun), new Sunlight { Range = 1100 });
            Shade(-1, 1);
            Shade(2.5, 5);
            var pieces = manager.GetBuffer<GarbageInstanceEntry>(order.Target);
            pieces.Clear();
            for (var i = 0; i < 9; i++)
            {
                pieces.Add(new GarbageInstanceEntry(Entity.Null, GameWorld.Get<GameDynamics>(manager).ElapsedTime + 0.5));
            }
            for (var i = 0; i < steps; i++)
            {
                SolarTick(world, 8f / steps);
            }
            // Taken after 1.5, 2.3 and 3.1 seconds, and after 5.9, 6.7 and 7.5.
            Assert.AreEqual(3, manager.GetBuffer<GarbageInstanceEntry>(order.Target).Length);
            Assert.AreEqual(0.3, manager.GetComponentData<Collector>(ship).PickupIn, 0.05);

            float3 At(double seconds)
            {
                var place = orbit;
                return place.UpdateAngle(default, 59721, seconds);
            }

            Entity Body(float3 place)
            {
                var body = CreateBody(manager, 0);
                manager.SetComponentData(body, LocalTransform.FromPosition(place));
                return body;
            }

            void Shade(double from, double until)
            {
                const float up = 0.05f;
                var middle = At((from + until) / 2);
                manager.AddComponentData(Body(math.lerp(middle, sun, up)),
                    new ShadowCaster { Radius = (1 - up) * math.distance(At(from), At(until)) / 2 });
            }
        }

        [Test]
        public void Energy_SuspendedOrbitDoesNotReusePreviousPickupTime()
        {
            using var world = new Unity.Entities.World("Suspended pickup");
            var manager = world.EntityManager;
            var (body, ship) = StartPickup(world);
            manager.SetEnabled(body, false);
            SolarTick(world, 20);
            manager.SetEnabled(body, true);
            SolarTick(world, 0.5f);
            Assert.AreEqual(1, Load(manager, ship));
            Assert.AreEqual(CollectionPhase.Collecting, manager.GetComponentData<Collector>(ship).Phase);
            SolarTick(world, 0.5f);
            Assert.AreEqual(2, Load(manager, ship));
        }

        private static (Entity body, Entity ship) StartPickup(Unity.Entities.World world)
        {
            var manager = world.EntityManager;
            world.CreateSystem<GameInitializer>();
            world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var body = CreateBody(manager, 0);
            var config = new GarbagePatchesSpawnerConfiguration(6, Vector2.one * 20, Vector2Int.one, 6);
            var patch = SetUpStation(manager, body, config);
            var ship = SetUpShip(manager, body, patch);
            manager.AddComponentData(patch, new OrbiterPoint(body));
            manager.AddComponentData(patch, LocalTransform.Identity);
            world.CreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            SolarTick(world, 10);
            Assert.AreEqual(1, Load(manager, ship));
            return (body, ship);
        }

        private static void CrossShadow(Unity.Entities.World world, Entity body, Orbiter orbit, bool sunrise, int steps)
        {
            var manager = world.EntityManager;
            manager.AddComponentData(body, new ShadowCaster { Radius = 17 });
            var sun = CreateBody(manager, 1000);
            manager.AddComponentData(sun, new Sunlight { Range = 1100 });
            // Put the tangent to the planet half a second ahead of the ship.
            var boundary = math.asin(17.0 / orbit.Radius) + math.asin(17.0 / 1000);
            var angle = orbit.CurrentAngle + math.PI_DBL / orbit.Period(59721) + math.PI_DBL;
            var source = new Orbiter(1000, angle + (sunrise ? -boundary : boundary));
            manager.SetComponentData(sun, LocalTransform.FromPosition(source.CalculateCurrentEllipticalPosition(default)));
            for (var i = 0; i < steps; i++)
            {
                SolarTick(world, 4f / steps);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(16)]
        public void Energy_FirstCellSettlingAfterDepletionWaitsForStowedPower(int recoverySteps)
        {
            using var world = new Unity.Entities.World("Power lost before pickup");
            var manager = world.EntityManager;
            world.CreateSystem<GameInitializer>();
            world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var body = manager.CreateEntity();
            var config = new GarbagePatchesSpawnerConfiguration(1, Vector2.one * 20, Vector2Int.one, 1, 3, 1);
            var patch = SetUpStation(manager, body, config);
            var ship = SetUpShip(manager, body, patch);
            manager.AddComponentData(patch, new OrbiterPoint(body));
            manager.AddComponentData(patch, LocalTransform.Identity);
            // After 0.25 s of work, opening, charging and refolding take just over four seconds.
            var fold = recoverySteps == 0 ? 0 : 1.625;
            manager.SetComponentData(ship, new ShipEnergy(10, 2, 1, fold) { Remaining = fold + 0.25 });
            world.CreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            world.CreateSystem<CollectionSystem>().Update(world.Unmanaged);
            Assert.AreEqual(CollectionPhase.WaitingForDebris, manager.GetComponentData<Collector>(ship).Phase);
            if (recoverySteps == 0)
            {
                SolarTick(world, 4);
                manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            }
            else
            {
                SolarTick(world, (float)fold);
                CrossShadow(world, body, manager.GetComponentData<Orbiter>(ship), true, recoverySteps);
                Assert.Greater(manager.GetComponentData<ShipEnergy>(ship).Deployment, 0);
            }
            Assert.AreEqual(0, Load(manager, ship));
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            SolarTick(world, 1);
            Assert.AreEqual(1, Load(manager, ship));
        }

        // In the game stations release before the ships work.
        internal static void SolarTick(Unity.Entities.World world, float seconds, bool release = false)
        {
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            world.SetTime(new TimeData(world.Time.ElapsedTime + seconds, seconds));
            world.GetExistingSystem<GameInitializer>().Update(world.Unmanaged);
            if (release)
            {
                world.GetExistingSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            }
            world.GetOrCreateSystem<OrbiterPointUpdateSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<SolarEnergySystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<OrbitingSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<CollectionSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<LedgerSystem>().Update(world.Unmanaged);
            playback.Update();
        }

        [Test]
        public void MissedLaunchReplansToTheSamePlaceWithoutStowing()
        {
            using var world = new Unity.Entities.World("Replan from a recovery coast");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var ship = RequestShip(manager, body, new Orbiter(26, 0.88));
            manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8) { Remaining = 2 });
            // Not the soonest one.
            var place = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[32].Entity;
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Place = place });
            SolarTick(world, 1);
            var wait = manager.GetComponentData<OrbitTransfer>(ship).UntilBurn;
            Assert.GreaterOrEqual(wait, 8);
            SolarTick(world, (float)wait + 9);
            Assert.AreEqual(place, manager.GetComponentData<Collector>(ship).Target);
            Assert.AreEqual(CollectionPhase.Searching, manager.GetComponentData<Collector>(ship).Phase);
            Assert.AreEqual(1, manager.GetComponentData<ShipEnergy>(ship).Deployment);
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            SolarTick(world, 1);
            Assert.AreEqual(place, manager.GetComponentData<Collector>(ship).Target);
            Assert.GreaterOrEqual(manager.GetComponentData<OrbitTransfer>(ship).UntilBurn, 8);
        }

        [Test]
        public void Energy_RejectsEmptyRequestsAndResumesOnlyAnAcceptedOrder()
        {
            using var world = new Unity.Entities.World("Battery and depot");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var anchor = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[8].Entity;
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var dock = manager.GetComponentData<FuelDepot>(station).Berth(manager.GetComponentData<Orbiter>(anchor));
            var ship = RequestShip(manager, body, dock);
            var empty = new ShipEnergy(10, 2, 1) { Remaining = 0 };
            manager.SetComponentData(ship, empty);
            manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0 });
            TickOrder(world, 10);
            Assert.IsFalse(manager.GetComponentData<CollectRequest>(ship).Pending);
            manager.SetComponentData(ship, new ShipEnergy(10, 2, 1));
            TickOrder(world, 1);
            Assert.AreEqual(CollectionPhase.Idle, manager.GetComponentData<Collector>(ship).Phase);
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Refuel });
            TickOrder(world, 2);
            TickOrder(world, 2);
            Assert.AreEqual(CollectionPhase.Refueling, manager.GetComponentData<Collector>(ship).Phase);
            var before = manager.GetComponentData<ShipFuel>(ship).Remaining;
            Assert.Greater(before, 0);
            manager.SetComponentData(ship, empty);
            TickOrder(world, 120);
            Assert.AreEqual(before, manager.GetComponentData<ShipFuel>(ship).Remaining);
            manager.SetComponentData(ship, new ShipEnergy(10, 2, 1) { Sunlit = true });
            TickOrder(world, 1);
            Assert.AreEqual(before + 0.15 / 120, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-8);
        }

        [Test]
        public void Energy_PickupDoesNotBankTimeWhenDepleted()
        {
            using var world = new Unity.Entities.World("Paused pickup");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var body = manager.CreateEntity();
            var config = new GarbagePatchesSpawnerConfiguration(3, Vector2.one * 20, Vector2Int.one, 3);
            var patch = SetUpStation(manager, body, config);
            var ship = SetUpShip(manager, body, patch);
            world.CreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            var collect = world.CreateSystem<CollectionSystem>();
            void Pickup(float seconds)
            {
                world.SetTime(new TimeData(world.Time.ElapsedTime + seconds, seconds));
                clock.Update(world.Unmanaged);
                collect.Update(world.Unmanaged);
                playback.Update();
            }
            Pickup(10);
            Assert.AreEqual(1, Load(manager, ship));
            manager.SetComponentData(ship, new ShipEnergy(10, 2, 1) { Remaining = 0 });
            Pickup(60);
            Assert.AreEqual(1, Load(manager, ship));
            manager.SetComponentData(ship, new ShipEnergy(10, 2, 1));
            Pickup(0.5f);
            Assert.AreEqual(1, Load(manager, ship));
            Pickup(0.5f);
            Assert.AreEqual(2, Load(manager, ship));
            Pickup(1);
            Assert.AreEqual(3, Load(manager, ship));
        }

        [TestCase(26, 44, 8)]
        [TestCase(44, 26, 8)]
        [TestCase(44, 44, 8)]
        [TestCase(44, 44, 0)]
        public void Fuel_ChargesBothBurnsAcrossStepSizes(double from, double to, double seconds)
        {
            using var world = new Unity.Entities.World("Fuel accounting");
            var manager = world.EntityManager;
            var body = CreateBody(manager, 0);
            var start = new Orbiter(from);
            var flight = OrbitTransfer.Plan(start, new Orbiter(to, 0.6), 59721, seconds);
            var ship = CreateOrbiter(manager, body, start);
            manager.AddComponentData(ship, flight);
            manager.AddComponentData(ship, new ShipFuel(1));
            manager.AddComponentData(ship, Immense);
            manager.AddComponent<ShipCargo>(ship);
            if (flight.Coasting)
            {
                StepOrbits(world, math.max(0, (float)flight.UntilBurn - 0.1f));
            }
            Assert.AreEqual(1, manager.GetComponentData<ShipFuel>(ship).Remaining);
            StepOrbits(world, 4);
            var partial = manager.GetComponentData<ShipFuel>(ship).Remaining;
            Assert.Less(partial, 1);
            var departure = manager.GetComponentData<OrbitTransfer>(ship).BurnDeltaV;
            StepOrbits(world, 10);
            var coast = manager.GetComponentData<ShipFuel>(ship).Remaining;
            Assert.AreEqual(1 - math.abs(departure), coast, 1e-7);
            if (seconds > 0)
            {
                Assert.Greater(partial, coast, "The first burn should spend fuel progressively");
            }
            StepOrbits(world, 100);
            Assert.AreEqual(coast, manager.GetComponentData<ShipFuel>(ship).Remaining);
            var other = CreateOrbiter(manager, body, start);
            manager.AddComponentData(other, flight);
            manager.AddComponentData(other, new ShipFuel(1));
            manager.AddComponentData(other, Immense);
            manager.AddComponent<ShipCargo>(other);
            StepOrbits(world, (float)flight.Remaining + 1);
            var arrival = manager.GetComponentData<OrbitTransfer>(ship).BurnDeltaV;
            var spent = math.abs(departure) + math.abs(arrival);
            Assert.AreEqual(spent, flight.TotalDeltaV, 1e-10);
            foreach (var entity in new[] { ship, other })
            {
                Assert.AreEqual(1 - spent, manager.GetComponentData<ShipFuel>(entity).Remaining, 1e-7);
            }
        }

        [Test]
        public void Fuel_ConsecutiveOrdersLeaveEnoughForTheDepotThatIsOrderedNext()
        {
            using var world = new Unity.Entities.World("Repeated trips");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var ship = RequestShip(manager, body, new Orbiter(26, 0.88));
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            foreach (var slot in new[] { 24, 48, 0, 8, 16 })
            {
                TickOrder(world, 1);
                var trip = manager.GetComponentData<Collector>(ship);
                Assert.IsFalse(trip.VisitingDepot);
                Assert.AreEqual(slot, manager.GetComponentData<GarbagePatch>(trip.Target).PatchIndex);
                var flight = manager.GetComponentData<OrbitTransfer>(ship);
                Assert.Greater(flight.Remaining, 0);
                StepOrbits(world, (float)flight.Remaining + 1);
                TickOrder(world, 1);
                playback.Update();
                // As if the hold were full.
                trip.Finish();
                manager.SetComponentData(ship, trip);
                manager.SetComponentData(ship, new CollectRequest { Pending = true });
            }
            TickOrder(world, 1);
            var waiting = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual((CollectionPhase.WaitingForDebris, 16),
                (waiting.Phase, manager.GetComponentData<GarbagePatch>(waiting.Target).PatchIndex), "No other pocket leaves enough for a depot");
            Assert.AreEqual(0, manager.GetComponentData<OrbitTransfer>(ship).Remaining);
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Refuel });
            TickOrder(world, 1);
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(5, Load(manager, ship));
            Assert.AreEqual(0, Cash(manager));
            Assert.AreEqual(CollectionPhase.FlyingToDepot, order.Phase);
            Assert.AreEqual(8, manager.GetComponentData<GarbagePatch>(order.Target).PatchIndex);
            var remaining = manager.GetComponentData<ShipFuel>(ship).Remaining;
            Assert.Greater(remaining, 0);
            Assert.Less(remaining, 0.01);
        }

        [Test]
        public void Fuel_ARefuelOrderFillsTheTankAtADepotOfItsOwnAndEndsThere()
        {
            using var world = new Unity.Entities.World("Refill");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var origin = new Orbiter(26, 0.88);
            var ship = RequestShip(manager, body, origin);
            var other = RequestShip(manager, body, origin);
            var budget = OrbitTransfer.Plan(origin, new Orbiter(44), 59721).TotalDeltaV;
            foreach (var (each, fuel) in new[] { (ship, budget + 1e-8), (other, 0.1) })
            {
                manager.SetComponentData(each, new ShipFuel(0.15) { Remaining = fuel });
                manager.SetComponentData(each, new CollectRequest { Pending = true, Action = OrderAction.Refuel });
            }
            world.CreateSystem<CollectionSystem>().Update(world.Unmanaged);
            var trip = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(CollectionPhase.FlyingToDepot, trip.Phase);
            Assert.IsTrue(manager.GetComponentData<Collector>(other).VisitingDepot);
            Assert.AreNotEqual(trip.Target, manager.GetComponentData<Collector>(other).Target);
            var depot = manager.GetComponentData<FuelDepot>(manager.GetComponentData<GarbageSpawnControl>(trip.Target).Station);
            StepOrbits(world, (float)manager.GetComponentData<OrbitTransfer>(ship).Remaining + 1);
            Assert.IsTrue(StationBerth.InFormation(manager.GetComponentData<Orbiter>(ship),
                depot.Berth(manager.GetComponentData<Orbiter>(trip.Target))));
            Assert.AreEqual(0, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-7);
            TickOrder(world, 1);
            TickOrder(world, 59);
            Assert.AreEqual(CollectionPhase.Refueling, manager.GetComponentData<Collector>(ship).Phase);
            Assert.AreEqual(0.075, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-7);
            TickOrder(world, 61);
            TickOrder(world, 600);
            Assert.AreEqual(0.15, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-9);
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual((CollectionPhase.Idle, Entity.Null), (order.Phase, order.Target));
            Assert.AreEqual(0, manager.GetComponentData<OrbitTransfer>(ship).Remaining);
        }

        [Test]
        public void Fuel_AnOrderThatNoPlaceCanServeEndsAtOnce()
        {
            using var world = new Unity.Entities.World("No affordable pickup");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var ship = RequestShip(manager, body, DepotBerth(manager, body, 8));
            manager.SetComponentData(ship, new ShipFuel(0.001));
            TickOrder(world, 1);
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual((CollectionPhase.Idle, Entity.Null), (order.Phase, order.Target));
        }

        [Test]
        public void Fuel_AClosedDepotSellsNothingAndOneThatClosesLaterStillOwesTheRest()
        {
            using var world = new Unity.Entities.World("Unavailable depot");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var station = DepotStation(manager, body, 8);
            var ship = RequestShip(manager, body, DepotBerth(manager, body, 8));
            manager.SetComponentData(ship, new ShipFuel(0.15) { Remaining = 0 });
            var refuel = new CollectRequest { Pending = true, Action = OrderAction.Refuel };
            manager.SetComponentData(ship, refuel);
            manager.SetEnabled(station, false);
            TickOrder(world, 1);
            manager.SetEnabled(station, true);
            TickOrder(world, 60);
            Assert.AreEqual((CollectionPhase.Idle, 0d), (manager.GetComponentData<Collector>(ship).Phase, manager.GetComponentData<ShipFuel>(ship).Remaining));

            manager.SetComponentData(ship, refuel);
            TickOrder(world, 1);
            TickOrder(world, 6);
            var fuel = manager.GetComponentData<ShipFuel>(ship).Remaining;
            Assert.That(fuel, Is.GreaterThan(0).And.LessThan(0.1));
            manager.DestroyEntity(station);
            TickOrder(world, 2);
            Assert.AreEqual(0.15, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-9);
            Assert.AreEqual((CollectionPhase.Idle, Entity.Null), (manager.GetComponentData<Collector>(ship).Phase, manager.GetComponentData<Collector>(ship).Target));
        }

        internal static Entity DepotStation(EntityManager manager, Entity body, int slot)
        {
            var anchor = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[slot].Entity;
            return manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
        }

        internal static Orbiter DepotBerth(EntityManager manager, Entity body, int slot)
        {
            var anchor = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[slot].Entity;
            return manager.GetComponentData<FuelDepot>(DepotStation(manager, body, slot)).Berth(manager.GetComponentData<Orbiter>(anchor));
        }

        // What a player would order who keeps a ship at work: this if some place allows it, or else fuel for it.
        internal static OrderAction Possible(EntityManager manager, Entity ship, OrderAction action)
        {
            using var offers = new PlaceSearch(manager).List(manager, ship, action, 0);
            return PlaceList.Soonest(offers.AsArray()) >= 0 ? action : OrderAction.Refuel;
        }

        internal static OrderAction Next(EntityManager manager, Entity ship)
        {
            return Possible(manager, ship, manager.GetComponentData<ShipCargo>(ship).Full ? OrderAction.Sell : OrderAction.Collect);
        }

        private static void TickOrder(Unity.Entities.World world, float seconds)
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + seconds, seconds));
            world.GetExistingSystem<GameInitializer>().Update(world.Unmanaged);
            world.GetOrCreateSystem<CollectionSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<LedgerSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<OrbitingSystem>().Update(world.Unmanaged);
        }

        [TestCase(false, 24, 32.8, 816)]
        [TestCase(true, 32, 234.9, 1018)]
        public void Collect_ChoosesTheFirstStockedLaunchWindow(bool emptyFirst, int slot, double wait, double arrival)
        {
            using var world = new Unity.Entities.World("Launch windows");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            if (emptyFirst)
            {
                var first = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[24].Entity;
                manager.GetBuffer<GarbageInstanceEntry>(first).Clear();
            }
            var ship = RequestShip(manager, body, new Orbiter(26, 0.88));
            world.CreateSystem<CollectionSystem>().Update(world.Unmanaged);
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(slot, manager.GetComponentData<GarbagePatch>(order.Target).PatchIndex);
            var flight = manager.GetComponentData<OrbitTransfer>(ship);
            Assert.AreEqual(wait, flight.UntilBurn, 0.1);
            Assert.AreEqual(arrival, flight.Remaining, 0.2);
        }

        [Test]
        public void FastForward_PreservesTheSeededBatchesAcrossStepSizes()
        {
            var coarse = SimulateProduction(4);
            var fine = SimulateProduction(2);
            CollectionAssert.AreEqual(fine, coarse);
        }

        [Test]
        public void FastForward_FillingTheLastSlotDiscardsMissedBatches()
        {
            using var world = new Unity.Entities.World("Production cap");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var config = new GarbagePatchesSpawnerConfiguration(2, Vector2.one, Vector2Int.one, 1);
            var patch = SetUpStation(manager, manager.CreateEntity(), config);
            spawn.Update(world.Unmanaged);
            world.SetTime(new TimeData(5, 5));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            var cells = manager.GetBuffer<GarbageInstanceEntry>(patch);
            Assert.AreEqual(2, cells.Length);
            cells.RemoveAt(0);
            world.SetTime(new TimeData(5.25, 0.25f));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
        }

        [Test]
        public void Collect_OnRingChoosesTheFastestSafePocketFromEveryStation()
        {
            using var world = new Unity.Entities.World("Same-ring choices");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var collect = world.CreateSystem<CollectionSystem>();
            var ship = RequestShip(manager, body, new Orbiter(44));
            var areas = manager.GetBuffer<OrbitalAreaBufferEntry>(body);
            for (var start = 0; start < 72; start += 8)
            {
                var anchor = areas[start].Entity;
                var cell = manager.GetBuffer<GarbageInstanceEntry>(anchor)[0];
                manager.GetBuffer<GarbageInstanceEntry>(anchor).Clear();
                var angle = manager.GetComponentData<Orbiter>(anchor).CurrentAngle +
                    manager.GetComponentData<GarbagePatch>(anchor).PocketAngle;
                manager.SetComponentData(ship, new Orbiter(44, angle));
                manager.SetComponentData(ship, new Collector { BurnSeconds = 8 });
                manager.SetComponentData(ship, new CollectRequest { Pending = true });
                collect.Update(world.Unmanaged);
                var order = manager.GetComponentData<Collector>(ship);
                var chosen = manager.GetComponentData<GarbagePatch>(order.Target).PatchIndex;
                Assert.AreEqual((start + 24) % 72, chosen, $"Departing slot {start}");
                var flight = manager.GetComponentData<OrbitTransfer>(ship);
                // Two halves of a burn, and before them half a turn: it brakes to get there sooner.
                Assert.AreEqual(new Orbiter(44).Period(59721) * 2 / 3 + 8 + 12, flight.Remaining, 0.001);
                manager.GetBuffer<GarbageInstanceEntry>(anchor).Add(cell);
            }
        }

        [Test]
        public void Collect_WaitsForTheReferencedBodyToReturn()
        {
            using var world = new Unity.Entities.World("Paused request");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var ship = RequestShip(manager, body, new Orbiter(26));
            manager.AddComponentData(CreateBody(manager, 1000), new Sunlight { Range = 1100 });
            manager.SetComponentData(ship, new ShipEnergy(10, 2, 1) { Remaining = 0 });
            SolarTick(world, 1);
            Assert.IsFalse(manager.GetComponentData<CollectRequest>(ship).Pending);
            Assert.IsTrue(manager.GetComponentData<ShipEnergy>(ship).Powered);
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            manager.AddComponent<Disabled>(body);
            SolarTick(world, 0.1f);
            Assert.IsTrue(manager.GetComponentData<CollectRequest>(ship).Pending);
            Assert.AreEqual(Entity.Null, manager.GetComponentData<Collector>(ship).Target);
            manager.RemoveComponent<Disabled>(body);
            SolarTick(world, 1);
            var target = manager.GetComponentData<Collector>(ship).Target;
            Assert.AreEqual(body, manager.GetComponentData<OrbiterPoint>(target).Body);
        }

        [Test]
        public void Orbiters_FollowTheirOwnPlanetWhenNamesMatch()
        {
            using var world = new Unity.Entities.World("Duplicate names");
            var manager = world.EntityManager;
            var first = CreateBody(manager, -100);
            var second = CreateBody(manager, 100);
            var moon = CreateOrbiter(manager, first, new Orbiter(26));
            var ship = CreateOrbiter(manager, second, new Orbiter(26));
            manager.AddComponent<OrbitTransfer>(ship);
            StepOrbits(world, 1);
            AssertCentered(manager, moon, first);
            AssertCentered(manager, ship, second);
        }

        [Test]
        public void Orbiters_PauseWhenTheirParentIsUnavailableAndResumeOnlyWithThatParent()
        {
            using var world = new Unity.Entities.World("Unavailable planet");
            var manager = world.EntityManager;
            var body = CreateBody(manager, 10);
            var moon = CreateOrbiter(manager, body, new Orbiter(44));
            var ship = CreateOrbiter(manager, body, new Orbiter(26));
            var flight = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(44, 2), 59721);
            manager.AddComponentData(ship, flight);
            StepOrbits(world, 1);
            var position = manager.GetComponentData<LocalTransform>(ship).Position;
            manager.AddComponent<Disabled>(body);
            StepOrbits(world, 3);
            Assert.AreEqual(position, manager.GetComponentData<LocalTransform>(ship).Position);
            Assert.AreEqual(1, manager.GetComponentData<Orbiter>(moon).Time);
            manager.RemoveComponent<Disabled>(body);
            StepOrbits(world, 2);
            Assert.AreEqual(3, manager.GetComponentData<Orbiter>(moon).Time);
            manager.DestroyEntity(body);
            CreateBody(manager, 500);
            StepOrbits(world, 4);
            Assert.AreEqual(3, manager.GetComponentData<Orbiter>(moon).Time);
            Assert.AreEqual(flight.Remaining - 3, manager.GetComponentData<OrbitTransfer>(ship).Remaining, 1e-6);
        }

        [Test]
        public void Orbiters_UseCurrentCentersFromTheFirstStepThroughTransferAndArrival()
        {
            using var world = new Unity.Entities.World("Moving centers");
            var manager = world.EntityManager;
            var planet = CreateRing(world);
            var slot = manager.GetBuffer<OrbitalAreaBufferEntry>(planet)[8].Entity;
            var moon = CreateBody(manager, 0);
            var probe = CreateOrbiter(manager, moon, new Orbiter(3));
            var sun = CreateBody(manager, 15);
            manager.AddComponentData(planet, new Orbiter(658));
            manager.AddComponentData(planet, new OrbiterPoint(sun));
            manager.AddComponentData(moon, new Orbiter(96, 1));
            manager.AddComponentData(moon, new OrbiterPoint(planet));
            var orbit = new Orbiter(26, 0.88);
            var ship = CreateOrbiter(manager, planet, orbit);
            var flight = OrbitTransfer.Plan(orbit, manager.GetComponentData<Orbiter>(slot), 59721);
            manager.AddComponentData(ship, flight);

            foreach (var delta in new[] { 0.125f, 2f, (float)flight.UntilBurn, 35f, (float)flight.Remaining })
            {
                StepOrbits(world, delta);
                AssertCentered(manager, planet, sun);
                AssertCentered(manager, moon, planet);
                AssertCentered(manager, probe, moon);
                AssertCentered(manager, slot, planet);
                AssertCentered(manager, ship, planet);
            }
            Assert.AreEqual(0, manager.GetComponentData<OrbitTransfer>(ship).Remaining);
            Assert.Less(math.distance(manager.GetComponentData<LocalTransform>(slot).Position,
                manager.GetComponentData<LocalTransform>(ship).Position), 0.0001f);
        }

        [Test]
        public void Orbiters_PauseTheWholeBranchForMissingOrCyclicAncestors()
        {
            using var world = new Unity.Entities.World("Broken hierarchy");
            var manager = world.EntityManager;
            var sun = CreateBody(manager, 10);
            var planet = CreateBody(manager, 0);
            manager.AddComponentData(planet, new Orbiter(100));
            manager.AddComponentData(planet, new OrbiterPoint(sun));
            var moon = CreateOrbiter(manager, planet, new Orbiter(10));
            StepOrbits(world, 1);
            var position = manager.GetComponentData<LocalTransform>(moon).Position;
            manager.AddComponent<Disabled>(sun);
            StepOrbits(world, 2);
            Assert.AreEqual(position, manager.GetComponentData<LocalTransform>(moon).Position);
            manager.RemoveComponent<Disabled>(sun);
            manager.AddComponentData(sun, new OrbiterPoint(planet));
            manager.AddComponentData(sun, new Orbiter(80));
            StepOrbits(world, 3);
            Assert.AreEqual(1, manager.GetComponentData<Orbiter>(planet).Time);
            Assert.AreEqual(1, manager.GetComponentData<Orbiter>(moon).Time);
            manager.RemoveComponent<OrbiterPoint>(sun);
            manager.RemoveComponent<Orbiter>(sun);
            StepOrbits(world, 4);
            Assert.AreEqual(5, manager.GetComponentData<Orbiter>(moon).Time);
            AssertCentered(manager, moon, planet);
        }

        [Test]
        public void ConcurrentTransfers_AdvanceBothShipsAndTheStationOnOneClock()
        {
            using var world = new Unity.Entities.World("Shared orbital clock");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var motion = world.CreateSystem<OrbitingSystem>();
            var origin = new Orbiter(26);
            var destination = new Orbiter(44, 2);
            var body = CreateBody(manager, 0);
            var station = CreateOrbiter(manager, body, destination);
            var first = CreateOrbiter(manager, body, origin);
            var second = CreateOrbiter(manager, body, origin);
            var flight = OrbitTransfer.Plan(origin, destination, 59721);
            manager.AddComponentData(first, flight);
            manager.AddComponentData(second, flight);
            world.SetTime(new TimeData(0.25, 0.25f));
            clock.Update(world.Unmanaged);
            motion.Update(world.Unmanaged);
            Assert.AreEqual(0.25, manager.GetComponentData<Orbiter>(station).Time, 0.0001);
            Assert.AreEqual(flight.Remaining - 0.25, manager.GetComponentData<OrbitTransfer>(first).Remaining, 0.0001);
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            query.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 120;
            clock.Update(world.Unmanaged);
            motion.Update(world.Unmanaged);
            Assert.AreEqual(30.25, query.GetSingleton<GameDynamics>().ElapsedTime, 0.0001);
            Assert.AreEqual(30.25, manager.GetComponentData<Orbiter>(station).Time, 0.0001);
            Assert.AreEqual(flight.Remaining - 30.25, manager.GetComponentData<OrbitTransfer>(second).Remaining, 0.0001);
            query.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 1;
            clock.Update(world.Unmanaged);
            motion.Update(world.Unmanaged);
            Assert.AreEqual(30.5, manager.GetComponentData<Orbiter>(station).Time, 0.0001);
        }

        // The launch wait, both burns and the coast, seen each time all speeds have reached the same moment.
        [Test]
        public void FastForward_FliesTheSameTripAtEverySpeed([ValueSource(typeof(GameDynamics), nameof(GameDynamics.Speeds))] int speed)
        {
            var (usual, fast) = (Fly(1), Fly(speed));
            Assert.AreEqual(usual.Count, fast.Count);
            for (var i = 0; i < usual.Count; i++)
            {
                var (expected, actual) = (usual[i], fast[i]);
                Assert.AreEqual(expected.Remaining, actual.Remaining, 1e-4, $"Time left at moment {i}");
                Assert.AreEqual(expected.Fuel, actual.Fuel, 1e-6, $"Fuel at moment {i}");
                Assert.Less(math.distance(expected.Position, actual.Position), 0.001f, $"Place at moment {i}");
            }
            Assert.AreEqual(0, fast[^1].Remaining, "Arrived");
            Assert.Less(fast[^1].Fuel, 1, "With both burns paid");
        }

        [Test]
        public void Pause_ChangesNothingAboutATrip()
        {
            CollectionAssert.AreEqual(Fly(20), Fly(20, true));
        }

        [Test]
        public void Pause_TakesAnOrderAndTheShipLeavesWhenTimeGoesOn()
        {
            using var world = new Unity.Entities.World("Order in a pause");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var ship = RequestShip(manager, body, new Orbiter(26, 0.88));
            manager.SetComponentData(ship, new CollectRequest());
            manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8) { Remaining = 50 });
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            SolarTick(world, 1);
            var (charge, place) = (manager.GetComponentData<ShipEnergy>(ship).Remaining, manager.GetComponentData<Orbiter>(ship).CurrentAngle);
            Assert.Less(charge, 50, "In the dark");
            query.GetSingletonRW<GameDynamics>().ValueRW.Paused = true;
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            SolarTick(world, 1);
            var plan = manager.GetComponentData<OrbitTransfer>(ship);
            var target = manager.GetComponentData<Collector>(ship).Target;
            Assert.AreNotEqual(Entity.Null, target, "The way is known at once");
            Assert.Greater(plan.UntilBurn, 0);
            for (var i = 0; i < 5; i++)
            {
                SolarTick(world, 60);
            }
            Assert.AreEqual(1, query.GetSingleton<GameDynamics>().ElapsedTime, 1e-6);
            Assert.AreEqual((target, plan.Remaining), (manager.GetComponentData<Collector>(ship).Target, manager.GetComponentData<OrbitTransfer>(ship).Remaining));
            Assert.AreEqual((charge, place), (manager.GetComponentData<ShipEnergy>(ship).Remaining, manager.GetComponentData<Orbiter>(ship).CurrentAngle));
            query.GetSingletonRW<GameDynamics>().ValueRW.Paused = false;
            SolarTick(world, 1);
            Assert.AreEqual(plan.Remaining - 1, manager.GetComponentData<OrbitTransfer>(ship).Remaining, 1e-6, "Off it goes");

            // Without power there is nobody to take an order, paused or not, and none comes back later.
            query.GetSingletonRW<GameDynamics>().ValueRW.Paused = true;
            var empty = RequestShip(manager, body, new Orbiter(26, 2));
            manager.SetComponentData(empty, new ShipEnergy(180, 2, 1, 8) { Remaining = 0 });
            SolarTick(world, 1);
            Assert.AreEqual((CollectionPhase.Idle, false), (manager.GetComponentData<Collector>(empty).Phase, manager.GetComponentData<CollectRequest>(empty).Pending));
        }

        [Test]
        public void Pause_SaleInTheBerthIsPaidOnceWhenTimeGoesOn()
        {
            using var world = new Unity.Entities.World("Sale in a pause");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var anchor = AddBuyer(manager, body);
            var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
            var ship = RequestShip(manager, body,
                manager.GetComponentData<CargoBuyer>(station).Berth(manager.GetComponentData<Orbiter>(anchor)));
            manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 8));
            manager.SetComponentData(ship, new ShipCargo { Count = 2, Capacity = 6 });
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            void Wait(bool paused, params float[] ticks)
            {
                query.GetSingletonRW<GameDynamics>().ValueRW.Paused = paused;
                foreach (var seconds in ticks)
                {
                    SolarTick(world, seconds);
                }
            }
            Wait(true, 1, 30, 30);
            Assert.AreEqual((0L, 2), (Cash(manager), Load(manager, ship)), "The wings cannot fold yet");
            Wait(false, 5);
            var wings = manager.GetComponentData<ShipEnergy>(ship).Deployment;
            Wait(true, 30, 30);
            Assert.AreEqual((0L, wings), (Cash(manager), manager.GetComponentData<ShipEnergy>(ship).Deployment), "Half folded");
            Wait(false, 5);
            Assert.AreEqual((26L, 0), (Cash(manager), Load(manager, ship)));
            Wait(true, 30);
            Wait(false, 5);
            Assert.AreEqual(26, Cash(manager), "Only once");
        }

        // What the ship does every 7.5 simulation seconds, in frames no longer than a sixteenth of a second. Pauses come
        // between all of them.
        private static List<(double Remaining, double Fuel, float3 Position)> Fly(int speed, bool pauses = false)
        {
            const float interval = 7.5f;
            var frames = (int)math.ceil(interval * 16 / speed);
            using var world = new Unity.Entities.World($"Flight at {speed}x");
            var manager = world.EntityManager;
            var body = CreateBody(manager, 0);
            var start = new Orbiter(26);
            var flight = OrbitTransfer.Plan(start, new Orbiter(44, 0.6), 59721, 8);
            var ship = CreateOrbiter(manager, body, start);
            manager.AddComponentData(ship, flight);
            manager.AddComponentData(ship, new ShipFuel(1));
            manager.AddComponentData(ship, Immense);
            manager.AddComponent<ShipCargo>(ship);
            world.GetOrCreateSystem<GameInitializer>();
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            query.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = speed;
            var seen = new List<(double, double, float3)>();
            for (var moment = 0; moment * interval < flight.Remaining + 10; moment++)
            {
                for (var i = 0; i < frames; i++)
                {
                    if (pauses)
                    {
                        query.GetSingletonRW<GameDynamics>().ValueRW.Paused = true;
                        StepOrbits(world, 1);
                        query.GetSingletonRW<GameDynamics>().ValueRW.Paused = false;
                    }
                    StepOrbits(world, interval / speed / frames);
                }
                Assert.AreEqual(speed, query.GetSingleton<GameDynamics>().Speed);
                seen.Add((manager.GetComponentData<OrbitTransfer>(ship).Remaining,
                    manager.GetComponentData<ShipFuel>(ship).Remaining, manager.GetComponentData<LocalTransform>(ship).Position));
            }
            return seen;
        }

        [Test]
        public void Debris_DisablingStationCancelsQueuedCellsAndPreservesAirborneCells()
        {
            using var world = new Unity.Entities.World("Station shutdown");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var config = new GarbagePatchesSpawnerConfiguration(3, Vector2.one * 20, Vector2Int.one, 3, 4, 1);
            var patch = SetUpStation(manager, manager.CreateEntity(), config);
            var station = manager.GetComponentData<GarbageSpawnControl>(patch).Station;
            spawn.Update(world.Unmanaged);
            var cells = manager.GetBuffer<GarbageInstanceEntry>(patch);
            var airborne = cells[0].Entity;
            var queued = cells[1].Entity;
            world.SetTime(new TimeData(0.5, 0.5f));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            var before = manager.GetComponentData<LocalTransform>(airborne).Position;
            manager.AddComponent<Disabled>(station);
            world.SetTime(new TimeData(5.5, 5));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            Assert.IsFalse(manager.HasComponent<LocalTransform>(queued));
            Assert.Less(manager.GetComponentData<LocalTransform>(airborne).Position.x, before.x);
        }

        [Test]
        public void Collect_TwoShipsShareAPocketAndBothStayForMore()
        {
            using var world = new Unity.Entities.World("Shared pocket");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var collect = world.CreateSystem<CollectionSystem>();
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var body = manager.CreateEntity();
            var config = new GarbagePatchesSpawnerConfiguration(3, Vector2.one * 20, Vector2Int.one, 3, 2, 1);
            var patch = SetUpStation(manager, body, config);
            var first = SetUpShip(manager, body, patch);
            var second = SetUpShip(manager, body, patch);
            spawn.Update(world.Unmanaged);
            for (var now = 3; now <= 4; now++)
            {
                world.SetTime(new TimeData(now, now == 3 ? 3 : 1));
                clock.Update(world.Unmanaged);
                spawn.Update(world.Unmanaged);
                collect.Update(world.Unmanaged);
                playback.Update();
            }
            foreach (var ship in new[] { first, second })
            {
                var order = manager.GetComponentData<Collector>(ship);
                Assert.AreEqual((CollectionPhase.WaitingForDebris, patch), (order.Phase, order.Target));
            }
            Assert.AreEqual((2, 1), (Load(manager, first), Load(manager, second)), "Each cell is taken once");
            Assert.IsTrue(manager.GetBuffer<GarbageInstanceEntry>(patch).IsEmpty);
        }

        [Test]
        public void Collect_SkipsUnavailableCellsWithoutLoadingThem()
        {
            using var world = new Unity.Entities.World("Unavailable cells");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var collect = world.CreateSystem<CollectionSystem>();
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var body = manager.CreateEntity();
            var config = new GarbagePatchesSpawnerConfiguration(2, Vector2.one * 20, Vector2Int.one, 2);
            var patch = SetUpStation(manager, body, config);
            var ship = SetUpShip(manager, body, patch);
            spawn.Update(world.Unmanaged);
            world.SetTime(new TimeData(8, 8));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            var pieces = manager.GetBuffer<GarbageInstanceEntry>(patch);
            var disabled = pieces[0].Entity;
            var removed = pieces[1].Entity;
            manager.AddComponent<Disabled>(disabled);
            manager.RemoveComponent<LocalTransform>(removed);
            collect.Update(world.Unmanaged);
            world.SetTime(new TimeData(9, 1));
            clock.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(0, Load(manager, ship));
            Assert.IsFalse(manager.Exists(disabled));
            Assert.IsFalse(manager.Exists(removed), "A transformless cell must not be orphaned at pickup");
            Assert.IsTrue(manager.GetBuffer<GarbageInstanceEntry>(patch).IsEmpty);
        }

        [Test]
        public void Debris_UnavailableStationsCannotReleaseOrAttractNewOrders()
        {
            using var world = new Unity.Entities.World("Unavailable station");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var collect = world.CreateSystem<CollectionSystem>();
            var body = manager.CreateEntity();
            var config = new GarbagePatchesSpawnerConfiguration(5, Vector2.one, Vector2Int.one, 1);
            var patch = SetUpStation(manager, body, config);
            var station = manager.GetComponentData<GarbageSpawnControl>(patch).Station;
            var ship = SetUpShip(manager, body, patch);
            spawn.Update(world.Unmanaged);
            manager.AddComponent<Disabled>(station);
            world.SetTime(new TimeData(2, 2));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            Assert.AreEqual(Entity.Null, manager.GetComponentData<Collector>(ship).Target);
            manager.RemoveComponent<Disabled>(station);
            manager.RemoveComponent<LocalTransform>(station);
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            Assert.AreEqual(CollectionPhase.Idle, manager.GetComponentData<Collector>(ship).Phase);
        }

        [Test]
        public void Debris_LeavesTheStationInSequenceAndSettlesInItsPocket()
        {
            using var world = new Unity.Entities.World("Station ejection");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var config = new GarbagePatchesSpawnerConfiguration(2, Vector2.one, Vector2Int.one, 2);
            var patch = SetUpStation(manager, manager.CreateEntity(), config);
            var station = manager.GetComponentData<GarbageSpawnControl>(patch).Station;
            var origin = new float3(0.5f, 0, 0.25f);
            manager.SetComponentData(station, LocalTransform.FromPosition(origin));
            world.SetTime(new TimeData(1, 1));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            var pieces = manager.GetBuffer<GarbageInstanceEntry>(patch);
            var first = pieces[0].Entity;
            var second = pieces[1].Entity;
            var initial = manager.GetComponentData<LocalTransform>(first);
            Assert.AreEqual(origin, initial.Position);
            Assert.AreEqual(origin, manager.GetComponentData<LocalTransform>(second).Position);
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            var moving = manager.GetComponentData<LocalTransform>(first);
            var following = manager.GetComponentData<LocalTransform>(second);
            Assert.Less(following.Position.x, origin.x);
            Assert.Less(moving.Position.x, following.Position.x);
            Assert.AreNotEqual(initial.Rotation, moving.Rotation);
            world.SetTime(new TimeData(12, 10));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            var final = manager.GetComponentData<LocalTransform>(first);
            var area = manager.GetComponentData<GarbagePatch>(patch);
            Assert.LessOrEqual(math.distance(final.Position, area.PocketCenter), area.PatchSize * 0.9f);
            Assert.Less(final.Position.x, moving.Position.x);
            Assert.AreEqual(initial.Scale, final.Scale);
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            Assert.AreEqual(final, manager.GetComponentData<LocalTransform>(first));
        }

        [Test]
        public void FastForward_CatchesUpProductionWithoutExceedingCapacity()
        {
            using var world = new Unity.Entities.World("Fast production");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var config = new GarbagePatchesSpawnerConfiguration(5, Vector2.one, Vector2Int.one, 0);
            var patch = SetUpStation(manager, manager.CreateEntity(), config);
            world.SetTime(new TimeData(0.1, 0.1f));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            query.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 20;
            world.SetTime(new TimeData(0.25, 0.15f));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            var pieces = manager.GetBuffer<GarbageInstanceEntry>(patch);
            Assert.AreEqual(3, pieces.Length);
            var first = manager.GetComponentData<LocalTransform>(pieces[0].Entity);
            var last = manager.GetComponentData<LocalTransform>(pieces[2].Entity);
            Assert.Less(first.Position.x, -1, "The oldest cell has already travelled two simulation seconds");
            Assert.Less(math.length(last.Position), 0.001f, "The newest cell just left the station");
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            Assert.AreEqual(5, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
        }

        [Test]
        public void WaitingOrder_LoadsEachCellOnceAndReleasesCapacityForNewDebris()
        {
            using var world = new Unity.Entities.World("Salvage");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var collect = world.CreateSystem<CollectionSystem>();
            var body = manager.CreateEntity();
            var config = new GarbagePatchesSpawnerConfiguration(2, Vector2.one, new Vector2Int(4, 4), 5);
            var patch = SetUpStation(manager, body, config);
            var ship = SetUpShip(manager, body, patch);
            world.SetTime(new TimeData(1, 0.1f));
            clock.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            Assert.AreEqual(CollectionPhase.WaitingForDebris, manager.GetComponentData<Collector>(ship).Phase, "Empty for now");
            spawn.Update(world.Unmanaged);
            Assert.AreEqual(2, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            var cell = manager.GetBuffer<GarbageInstanceEntry>(patch)[0].Entity;
            Assert.That(manager.GetComponentData<LocalTransform>(cell).Scale, Is.InRange(0.35f, 0.625f));
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(0, Load(manager, ship), "Cells in transit cannot be loaded");
            Assert.AreEqual(CollectionPhase.WaitingForDebris, manager.GetComponentData<Collector>(ship).Phase);
            world.SetTime(new TimeData(11, 10));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(2, Load(manager, ship), "Both settled more than a second ago");
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            collect.Update(world.Unmanaged);
            Assert.AreEqual(2, Load(manager, ship));
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            query.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 20;
            world.SetTime(new TimeData(11.05, 0.05f));
            clock.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(0, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            var result = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(2, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            Assert.AreEqual(CollectionPhase.WaitingForDebris, result.Phase);
            Assert.AreEqual(2, Load(manager, ship));
            var fresh = manager.GetBuffer<GarbageInstanceEntry>(patch)[0].Entity;
            Assert.Greater(manager.GetComponentData<LocalTransform>(fresh).Position.x, -3,
                "A full pocket must not accumulate releases from the distant past");
        }

        [Test]
        public void Collect_GoesOnWithCellsThatSettleLater()
        {
            using var world = new Unity.Entities.World("Partial arrival");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var collect = world.CreateSystem<CollectionSystem>();
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var body = manager.CreateEntity();
            var config = new GarbagePatchesSpawnerConfiguration(2, Vector2.one, Vector2Int.one, 2, 2, 1);
            var patch = SetUpStation(manager, body, config);
            var ship = SetUpShip(manager, body, patch);
            world.SetTime(new TimeData(2, 2));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            playback.Update();
            var order = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(CollectionPhase.WaitingForDebris, order.Phase);
            Assert.AreEqual(1, Load(manager, ship));
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            clock.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            Assert.AreEqual(2, Load(manager, ship));
        }

        private static int Load(EntityManager manager, Entity ship)
        {
            return manager.GetComponentData<ShipCargo>(ship).Count;
        }

        internal static long Cash(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(GameResources));
            return query.GetSingleton<GameResources>().Cash;
        }

        internal static Entity CreateRing(Unity.Entities.World world, int cells = 1)
        {
            var manager = world.EntityManager;
            var prefab = manager.CreateEntity(typeof(Prefab), typeof(LocalTransform));
            manager.SetComponentData(prefab, LocalTransform.Identity);
            var assets = manager.CreateSingleton(new GameAssetReference(prefab, prefab));
            manager.AddBuffer<StationPrefab>(assets).Add(new StationPrefab { Value = prefab });
            var body = CreateBody(manager, 0);
            manager.AddComponentData(body, new GarbagePatchesSpawnerConfiguration(cells, Vector2.one, Vector2Int.one, cells));
            manager.AddBuffer<OrbitalAreaBufferEntry>(body);
            var ring = new PatchedOrbitAreaConfigurationEntry(body, OrbitableAreaType.Gargabe, 72, 44, 5, 9);
            manager.AddBuffer<PatchedOrbitAreaConfigurationEntry>(body).Add(ring);
            world.CreateSystem<GameInitializer>().Update(world.Unmanaged);
            world.CreateSystem<OrbitalPatchInstancingSystem>().Update(world.Unmanaged);
            world.CreateSystem<GarbagePatchActivatorSystem>().Update(world.Unmanaged);
            world.CreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            for (var i = 8; i < 72; i += 24)
            {
                var anchor = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[i].Entity;
                var station = manager.GetComponentData<GarbageSpawnControl>(anchor).Station;
                manager.AddComponentData(station, new FuelDepot { DockDistance = 3.5f, FullTankSeconds = 120 });
            }
            return body;
        }

        private static LocalTransform[] SimulateProduction(int step)
        {
            using var world = new Unity.Entities.World("Seeded production");
            var manager = world.EntityManager;
            var clock = world.CreateSystem<GameInitializer>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var config = new GarbagePatchesSpawnerConfiguration(20, Vector2.one, new Vector2Int(1, 3));
            var patch = SetUpStation(manager, manager.CreateEntity(), config);
            spawn.Update(world.Unmanaged);
            for (var now = step; now <= 8; now += step)
            {
                world.SetTime(new TimeData(now, step));
                clock.Update(world.Unmanaged);
                spawn.Update(world.Unmanaged);
            }
            var cells = manager.GetBuffer<GarbageInstanceEntry>(patch);
            var result = new LocalTransform[cells.Length];
            for (var i = 0; i < cells.Length; i++)
            {
                result[i] = manager.GetComponentData<LocalTransform>(cells[i].Entity);
            }
            return result;
        }

        private static Entity SetUpStation(EntityManager manager, Entity body, GarbagePatchesSpawnerConfiguration config)
        {
            var prefab = manager.CreateEntity(typeof(Prefab), typeof(LocalTransform));
            manager.SetComponentData(prefab, LocalTransform.FromScale(0.5f));
            manager.AddComponentData(manager.CreateEntity(), new GameAssetReference(prefab, Entity.Null));
            var patch = manager.CreateEntity();
            var ring = new PatchedOrbitAreaConfigurationEntry(Entity.Null, OrbitableAreaType.Gargabe, 42, 20, 5);
            manager.AddComponentData(patch, new GarbagePatch(body, config, ring, 3, 0) { IsActive = true });
            manager.AddComponentData(patch, new Orbiter(20));
            manager.AddComponentData(patch, new GarbageSpawnControl
            {
                Station = manager.CreateEntity(typeof(LocalTransform)),
                Random = new Unity.Mathematics.Random(42)
            });
            manager.AddBuffer<GarbageInstanceEntry>(patch);
            manager.AddBuffer<OrbitalAreaBufferEntry>(body).Add(new OrbitalAreaBufferEntry(ring.OrbitableAreaType, patch));
            return patch;
        }

        internal static void StepOrbits(Unity.Entities.World world, float delta)
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + delta, delta));
            world.GetOrCreateSystem<GameInitializer>().Update(world.Unmanaged);
            world.GetOrCreateSystem<OrbiterPointUpdateSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<OrbitingSystem>().Update(world.Unmanaged);
        }

        private static void AssertCentered(EntityManager manager, Entity child, Entity parent)
        {
            var center = manager.GetComponentData<LocalTransform>(parent).Position;
            var expected = manager.GetComponentData<Orbiter>(child).CalculateCurrentEllipticalPosition(center);
            var actual = manager.GetComponentData<LocalTransform>(child).Position;
            Assert.Less(math.distance(expected, actual), 0.0001f, $"Orbit of {child} around {parent}");
        }

        internal static Entity CreateBody(EntityManager manager, float x)
        {
            var body = manager.CreateEntity();
            SetUpBody(manager, body, x);
            return body;
        }

        private static void SetUpBody(EntityManager manager, Entity body, float x)
        {
            var position = new float3(x, 0, 0);
            manager.AddComponent<Orbitable>(body);
            manager.AddComponentData(body, LocalTransform.FromPosition(position));
            manager.AddComponentData(body, new AstronomicalBody("Earth", 59721));
            manager.World.GetOrCreateSystem<OrbiterPointUpdateSystem>().Update(manager.World.Unmanaged);
        }

        private static Entity CreateOrbiter(EntityManager manager, Entity body, Orbiter orbit)
        {
            var entity = manager.CreateEntity();
            manager.AddComponentData(entity, LocalTransform.Identity);
            manager.AddComponentData(entity, orbit);
            manager.AddComponentData(entity, new OrbiterPoint(body));
            return entity;
        }

        private static Entity SetUpShip(EntityManager manager, Entity body, Entity patch)
        {
            if (!manager.HasComponent<Orbitable>(body))
            {
                SetUpBody(manager, body, 0);
            }
            return RequestShip(manager, body, new Orbiter(20, manager.GetComponentData<GarbagePatch>(patch).PocketAngle));
        }

        internal static Entity RequestShip(EntityManager manager, Entity body, Orbiter orbit)
        {
            var ship = CreateOrbiter(manager, body, orbit);
            manager.AddComponent<OrbitTransfer>(ship);
            manager.AddComponentData(ship, new ShipFuel(0.15));
            manager.AddComponentData(ship, Immense);
            manager.AddComponentData(ship, new ShipEnergy(180, 2, 1));
            manager.AddComponentData(ship, new ShipCargo { Capacity = 24 });
            manager.AddComponentData(ship, new Collector { SecondsPerPiece = 1, BurnSeconds = 8 });
            manager.AddComponentData(ship, new CollectRequest { Pending = true });
            return ship;
        }
    }
}
