using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // What parts, fuel and cargo weigh, and what that does to flights.
    public class WeightTests
    {
        private const double Leg = ShipSpecs.FirstFlight;

        [Test]
        public void EveryPartAndEveryCellMakesTheSameTripDearer()
        {
            var catalog = ShipBlueprintTests.Catalog();
            var mochi = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            var usual = mochi.Weight.Spent(Leg, 0, mochi.FuelCapacity);
            Assert.AreEqual(9.6, mochi.Weight.Total(0, mochi.FuelCapacity), 1e-4);
            Assert.AreEqual(12, mochi.Weight.Total(24, mochi.FuelCapacity), 1e-4);
            Assert.Greater(mochi.Weight.Spent(Leg, 24, mochi.FuelCapacity), usual * 1.2);
            foreach (var module in catalog.Modules)
            {
                Assert.Greater(module.Weight, 0, module.Id);
                var heavier = mochi;
                heavier.Add(module);
                Assert.Greater(heavier.Weight.Spent(Leg, 0, mochi.FuelCapacity), usual, module.Id);
            }
        }

        [Test]
        public void EachFurtherTankAddsFewerFlightsAndBoostersShortenBurns()
        {
            var ship = ShipBlueprintTests.Mochi();
            var last = double.MaxValue;
            for (var tanks = 2; tanks < 100; tanks++)
            {
                var before = ShipBlueprintTests.Derive(ship).FullRange;
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", Vector3.zero));
                var gain = ShipBlueprintTests.Derive(ship).FullRange - before;
                Assert.That(gain, Is.GreaterThan(0).And.LessThan(last), $"Tank {tanks}");
                last = gain;
            }
            var weak = ShipBlueprintTests.Derive(ship).FullBurnSeconds;
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", Vector3.zero));
            Assert.Less(ShipBlueprintTests.Derive(ship).FullBurnSeconds, weak * 0.7);
        }

        // At 60 frames a second, at 120 times the speed and in one go.
        [TestCase(0)]
        [TestCase(24)]
        public void TheSameFlightCostsTheSameAtEverySpeed(int cells)
        {
            var spent = new List<double>();
            foreach (var step in new[] { 1f / 60, 2, 40, 5000 })
            {
                using var world = new Unity.Entities.World("Steps");
                var manager = world.EntityManager;
                var body = CollectionTests.CreateRing(world);
                var ship = Equip(manager, body, ShipBlueprintTests.Mochi(), new Orbiter(44));
                manager.SetComponentData(ship, new CollectRequest());
                manager.SetComponentData(ship, new ShipCargo { Count = cells, Capacity = 24 });
                var flight = OrbitTransfer.Plan(new Orbiter(44), new Orbiter(44, 2), 59721, 10);
                manager.SetComponentData(ship, flight);
                var weight = manager.GetComponentData<ShipWeight>(ship);
                var full = manager.GetComponentData<ShipFuel>(ship).Remaining;
                var planned = weight.Spent(flight.TotalDeltaV, cells, full);
                // Coarse until just before each burn, so the fine steps are spent where they matter.
                while (manager.GetComponentData<OrbitTransfer>(ship).Remaining > 0)
                {
                    var next = manager.GetComponentData<OrbitTransfer>(ship);
                    var skip = next.Burning ? 0 : (float)next.UntilBurn - 0.5f;
                    CollectionTests.StepOrbits(world, math.max(step, skip));
                }
                spent.Add(full - manager.GetComponentData<ShipFuel>(ship).Remaining);
                Assert.AreEqual(planned, spent[^1], 1e-9, $"{step} s");
            }
            Assert.AreEqual(4, spent.Count);
        }

        // The pocket may fill the hold, and the ship must still get to a depot and on to a buyer.
        [TestCase("starter")]
        [TestCase("mochi")]
        [TestCase("large hold")]
        [TestCase("full")]
        public void AnAcceptedOrderNeverStrandsAShipThatFillsItsHold(string name)
        {
            using var world = new Unity.Entities.World("Reserve");
            var manager = world.EntityManager;
            var body = CollectionTests.CreateRing(world);
            CollectionTests.AddBuyer(manager, body);
            var design = Design(name);
            var accepted = 0;
            for (var level = 1; level <= 40; level++)
            {
                // Any pocket, with any amount of fuel in the tank.
                var start = manager.GetBuffer<OrbitalAreaBufferEntry>(body)[level % 9 * 8].Entity;
                var pocket = manager.GetComponentData<GarbagePatch>(start).PocketOrbit(manager.GetComponentData<Orbiter>(start));
                var ship = Equip(manager, body, design, new Orbiter(44, pocket.CurrentAngle + 0.3));
                var tank = manager.GetComponentData<ShipFuel>(ship);
                tank.Remaining = tank.Capacity * level / 40;
                manager.SetComponentData(ship, tank);
                Plan(world);
                var order = manager.GetComponentData<Collector>(ship);
                if (order.Target != Entity.Null && !order.VisitingDepot)
                {
                    accepted++;
                    Arrive(world, ship);
                    var cargo = manager.GetComponentData<ShipCargo>(ship);
                    cargo.Count = cargo.Capacity;
                    manager.SetComponentData(ship, cargo);
                    order = new Collector { SecondsPerPiece = order.SecondsPerPiece, BurnSeconds = order.BurnSeconds };
                    manager.SetComponentData(ship, order);
                    manager.SetComponentData(ship, new CollectRequest { Pending = true, Sell = true });
                    for (var leg = 0; leg < 4 && order.Phase != CollectionPhase.FlyingToBuyer; leg++)
                    {
                        Plan(world);
                        order = manager.GetComponentData<Collector>(ship);
                        Assert.AreNotEqual(CollectionPhase.NoFuelRoute, order.Phase, $"{name} left with {level}/40 of a tank");
                        if (order.VisitingDepot)
                        {
                            Arrive(world, ship);
                            tank.Remaining = tank.Capacity;
                            manager.SetComponentData(ship, tank);
                            order.Phase = CollectionPhase.Searching;
                            order.Target = Entity.Null;
                            manager.SetComponentData(ship, order);
                        }
                    }
                    Assert.AreEqual(CollectionPhase.FlyingToBuyer, order.Phase, name);
                }
                manager.DestroyEntity(ship);
            }
            Assert.Greater(accepted, 10);
        }

        [Test]
        public void TwoShipsPlannedTogetherEachPayForTheirOwnWeight()
        {
            using var world = new Unity.Entities.World("Two weights");
            var manager = world.EntityManager;
            var body = CollectionTests.CreateRing(world);
            var light = Equip(manager, body, ShipBlueprintTests.Mochi(), new Orbiter(26, 0.88));
            var heavy = Equip(manager, body, BigShipTests.Full(), new Orbiter(26, 0.5));
            manager.SetComponentData(heavy, new ShipCargo { Count = 60, Capacity = 64 });
            Plan(world);
            var longest = 0.0;
            var left = new Dictionary<Entity, double>();
            foreach (var ship in new[] { light, heavy })
            {
                var flight = manager.GetComponentData<OrbitTransfer>(ship);
                Assert.Greater(flight.Remaining, 0);
                longest = math.max(longest, flight.Remaining);
                var fuel = manager.GetComponentData<ShipFuel>(ship).Remaining;
                var cells = manager.GetComponentData<ShipCargo>(ship).Count;
                left[ship] = fuel - manager.GetComponentData<ShipWeight>(ship).Spent(flight.TotalDeltaV, cells, fuel);
            }
            CollectionTests.StepOrbits(world, (float)longest + 1);
            foreach (var (ship, expected) in left)
            {
                Assert.AreEqual(expected, manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-9);
            }
            Assert.Greater(0.75 - left[heavy], 2 * (0.15 - left[light]));
        }

        [Test]
        public void AShipShortOfEnergyKeepsItsOrderAndLeavesOnceCharged()
        {
            using var world = new Unity.Entities.World("Low battery");
            var manager = world.EntityManager;
            var body = CollectionTests.CreateRing(world);
            var ship = Equip(manager, body, ShipBlueprintTests.Mochi(), new Orbiter(26, 0.88));
            var energy = manager.GetComponentData<ShipEnergy>(ship);
            Assert.AreEqual(10, energy.Ignition);
            Assert.Greater(energy.Capacity, 5 * energy.Ignition, "A full battery is more than enough");
            energy.Remaining = 19.9;
            manager.SetComponentData(ship, energy);
            for (var i = 0; i < 3; i++)
            {
                Plan(world);
                Assert.AreEqual(CollectionPhase.Searching, manager.GetComponentData<Collector>(ship).Phase);
                Assert.AreEqual(0, manager.GetComponentData<OrbitTransfer>(ship).Remaining);
            }
            energy.Remaining = 20;
            manager.SetComponentData(ship, energy);
            Plan(world);
            Assert.AreNotEqual(Entity.Null, manager.GetComponentData<Collector>(ship).Target);
            Assert.Greater(manager.GetComponentData<OrbitTransfer>(ship).Remaining, 0);
        }

        [Test]
        public void ABatteryTooSmallForATripIsNoPower()
        {
            var specs = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            Assert.IsTrue(specs.Flightworthy);
            specs.EnergyCapacity = 2 * specs.IgnitionEnergy;
            Assert.IsTrue(specs.Flightworthy);
            specs.EnergyCapacity -= 0.1f;
            Assert.AreEqual(ShipNeeds.Power, specs.Missing);
        }

        [Test]
        public void FuelThatIsEnoughForAnEmptyShipMayNotBeForALoadedOne()
        {
            var specs = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi("hold.large"));
            var enough = 0.0;
            while (!FirstTrip.CanReachDepot(specs, new ShipFuel(0.15) { Remaining = enough }, 0))
            {
                enough += 0.0001;
            }
            var tank = new ShipFuel(0.15) { Remaining = enough };
            Assert.IsFalse(FirstTrip.CanReachDepot(specs, tank, 40));
            tank.Remaining *= 1.6;
            Assert.IsTrue(FirstTrip.CanReachDepot(specs, tank, 40));
        }

        [Test]
        public void ADesignTooHeavyForItsTankStaysInTheYard()
        {
            var ship = ShipBlueprintTests.Mochi();
            for (var i = 0; i < 40; i++)
            {
                ship.Parts.Add(ShipLaunchTests.Part("hold.large", Vector3.zero));
            }
            Assert.IsFalse(FirstTrip.CanFinish(ShipBlueprintTests.Derive(ship)));
        }

        private static ShipBlueprint Design(string name)
        {
            var ship = name == "full" ? BigShipTests.Full() : ShipBlueprintTests.Mochi(name == "large hold" ? "hold.large" : "hold.standard");
            if (name == "starter")
            {
                ship.Parts.RemoveAt(1);
            }
            return ship;
        }

        private static Entity Equip(EntityManager manager, Entity body, ShipBlueprint design, Orbiter orbit)
        {
            var ship = CollectionTests.RequestShip(manager, body, orbit);
            ShipBlueprintTests.Derive(design).Outfit(manager, ship, design.Name);
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            return ship;
        }

        // Without a sun, so the ships do not depend on it here.
        private static void Plan(Unity.Entities.World world)
        {
            world.GetOrCreateSystem<CollectionSystem>().Update(world.Unmanaged);
        }

        private static void Arrive(Unity.Entities.World world, Entity ship)
        {
            var remaining = (float)world.EntityManager.GetComponentData<OrbitTransfer>(ship).Remaining;
            if (remaining > 0)
            {
                CollectionTests.StepOrbits(world, remaining + 1);
            }
        }
    }
}
