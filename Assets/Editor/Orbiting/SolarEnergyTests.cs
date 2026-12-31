using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Tests.Garbage;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.Orbiting
{
    public class SolarEnergyTests
    {
        private const float Mass = 59721;
        private Unity.Entities.World _world;
        private EntityManager _manager;
        private Entity _sun;
        private Entity _planet;
        private int _steps;

        [SetUp]
        public void SetUp()
        {
            _steps = 0;
            _world = new Unity.Entities.World("Eclipse");
            _manager = _world.EntityManager;
            _world.CreateSystem<GameInitializer>();
            _sun = Body(1000);
            _manager.AddComponentData(_sun, new Sunlight { Range = 1100 });
            _planet = Body(0);
            _manager.AddComponentData(_planet, new ShadowCaster { Radius = 17 });
        }

        [TearDown]
        public void TearDown()
        {
            _world.Dispose();
        }

        [Test]
        public void CapacityControlsSurvivalInShadowAndEachShipRechargesIndependently()
        {
            var small = Ship(math.PI_DBL, 3);
            var large = Ship(math.PI_DBL, 90);
            var day = Ship(0, 100, 4);
            Step(5);
            Assert.AreEqual(0, Energy(small).Remaining);
            Assert.IsFalse(Energy(small).Sunlit);
            Assert.AreEqual(85, Energy(large).Remaining);
            Assert.AreEqual(14, Energy(day).Remaining);
            Step(150);
            Assert.IsTrue(Energy(small).Sunlit);
            Assert.AreEqual(3, Energy(small).Remaining);
            Assert.AreEqual(100, Energy(day).Remaining);
        }

        [Test]
        public void MoonBetweenShipAndSunCastsShadowOnlyWhileAligned()
        {
            var ship = Ship(0, 100, 50);
            var moon = Body(0);
            _manager.AddComponentData(moon, new Orbiter(96));
            _manager.AddComponentData(moon, new OrbiterPoint(_planet));
            _manager.AddComponentData(moon, new ShadowCaster { Radius = 4.5f });
            Step(1);
            Assert.IsFalse(Energy(ship).Sunlit);
            _manager.SetEnabled(moon, false);
            Step(1);
            Assert.IsTrue(Energy(ship).Sunlit);
            _manager.SetEnabled(moon, true);
            Step(80);
            Assert.IsTrue(Energy(ship).Sunlit);
            Assert.That(Energy(ship).Remaining, Is.InRange(15, 25));
            _manager.SetComponentData(moon, new Orbiter(96, math.PI_DBL));
            Step(1);
            Assert.IsTrue(Energy(ship).Sunlit);
        }

        [Test]
        public void ABriefEclipseInsideOneSecondMatchesFineSteps()
        {
            var ship = Ship(0, 100, 50);
            var moon = Body(0);
            var orbit = new Orbiter(96, 0.00035);
            _manager.AddComponentData(moon, orbit);
            _manager.AddComponentData(moon, new OrbiterPoint(_planet));
            _manager.AddComponentData(moon, new ShadowCaster { Radius = 0.030905f });
            Step(1);
            var coarse = Energy(ship);
            _manager.SetComponentData(moon, orbit);
            _manager.SetComponentData(ship, new Orbiter(26));
            _manager.SetComponentData(ship, new ShipEnergy(100, 2, 1) { Remaining = 50 });
            for (var i = 0; i < 32; i++)
            {
                Step(1f / 32);
            }
            Assert.IsTrue(coarse.Sunlit);
            Assert.Less(Energy(ship).Remaining, 50);
            Assert.AreEqual(Energy(ship).Remaining, coarse.Remaining, 0.002);
        }

        [Test]
        public void RangeAndMissingLightDrainTheBatteryAndDisabledParentSuspendsTime()
        {
            var ship = Ship(0, 100, 50);
            _manager.SetComponentData(_sun, new Sunlight { Range = 970 });
            Step(2);
            Assert.AreEqual(48, Energy(ship).Remaining);
            _manager.SetComponentData(_sun, new Sunlight { Range = 975 });
            Step(2);
            Assert.AreEqual(52, Energy(ship).Remaining);
            _manager.DestroyEntity(_sun);
            Step(3);
            Assert.AreEqual(49, Energy(ship).Remaining);
            _manager.SetEnabled(_planet, false);
            Step(10);
            Assert.AreEqual(49, Energy(ship).Remaining);
        }

        [Test]
        public void FastForwardIntegratesBothEdgesOfAnEclipseWithMovingParents()
        {
            _manager.AddComponentData(_planet, new Orbiter(658));
            _manager.AddComponentData(_planet, new OrbiterPoint(_sun));
            var ship = Ship(-1.1, 2000, 600);
            Step(400);
            var coarse = Energy(ship);
            Assert.IsTrue(coarse.Sunlit);
            Assert.That(coarse.Remaining, Is.InRange(500, 800));
            _manager.SetComponentData(_planet, new Orbiter(658));
            _manager.SetComponentData(ship, new Orbiter(26, -1.1));
            _manager.SetComponentData(ship, new ShipEnergy(2000, 2, 1) { Remaining = 600 });
            for (var i = 0; i < 100; i++)
            {
                Step(4);
            }
            Assert.AreEqual(coarse.Remaining, Energy(ship).Remaining, 0.002);
        }

        [Test]
        public void PanelsFoldBeforeBothBurnsAndChargeOnlyOnTheOpenCoast()
        {
            _manager.RemoveComponent<ShadowCaster>(_planet);
            var ship = Ship(0, 10000);
            var battery = new ShipEnergy(10000, 2, 1, 3) { Remaining = 10 };
            var flight = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(26, 0.6), Mass, 8, 3);
            _manager.SetComponentData(ship, battery);
            _manager.SetComponentData(ship, flight);
            Step(1.5f);
            Assert.AreEqual(0.5f, Energy(ship).Deployment, 1e-5);
            Step(1.5f);
            Assert.IsTrue(_manager.GetComponentData<OrbitTransfer>(ship).Burning);
            Assert.AreEqual(0, Energy(ship).Deployment);
            Step(9.5f);
            Assert.AreEqual(0.5f, Energy(ship).Deployment, 1e-5);
            Assert.AreEqual(10, Energy(ship).Remaining);
            Step(2.5f);
            Assert.AreEqual(1, Energy(ship).Deployment);
            Assert.AreEqual(12, Energy(ship).Remaining, 1e-5);
            Step((float)_manager.GetComponentData<OrbitTransfer>(ship).UntilBurn - 1.5f);
            Assert.AreEqual(0.5f, Energy(ship).Deployment, 0.001f);
            var charge = Energy(ship).Remaining;
            Step(6);
            Assert.IsTrue(_manager.GetComponentData<OrbitTransfer>(ship).Circularizing);
            Assert.AreEqual(0, Energy(ship).Deployment);
            Assert.AreEqual(charge, Energy(ship).Remaining);
            Step(8);
            Assert.AreEqual(1, Energy(ship).Deployment);
            Assert.AreEqual(charge + 3, Energy(ship).Remaining, 0.001);

            _manager.SetComponentData(ship, new Orbiter(26));
            _manager.SetComponentData(ship, battery);
            _manager.SetComponentData(ship, flight);
            Step((float)flight.Remaining + 4.5f);
            Assert.AreEqual(charge + 3, Energy(ship).Remaining, 0.001, "A single tick spans both burns");
        }

        [Test]
        public void LaunchWindowTooCloseForFoldingSkipsToTheNextAlignment()
        {
            var start = new Orbiter(26);
            var target = new Orbiter(44, 0.6);
            var wait = OrbitTransfer.Plan(start, target, Mass).UntilBurn - 1;
            start.UpdateAngle(default, Mass, wait);
            target.UpdateAngle(default, Mass, wait);
            Assert.AreEqual(1, OrbitTransfer.Plan(start, target, Mass).UntilBurn, 0.001);
            var plan = OrbitTransfer.Plan(start, target, Mass, 8, 3);
            Assert.Greater(plan.UntilBurn, 3);
            var elapsed = plan.Remaining;
            plan.Advance(ref start, Mass, elapsed);
            Assert.Less(math.distance(start.CalculateCurrentEllipticalPosition(default),
                target.UpdateAngle(default, Mass, elapsed)), 0.001);
        }

        [Test]
        public void EmptyAtLaunchMissesWindowButAnIgnitedTransferFinishesBothBurns()
        {
            var start = new Orbiter(26);
            var flight = OrbitTransfer.Plan(start, new Orbiter(44, 0.6), Mass);
            Assert.Greater(flight.UntilBurn, 1);
            _manager.DestroyEntity(_sun);
            var waiting = Ship(0, 1);
            var flying = Ship(0, flight.UntilBurn + 1);
            foreach (var ship in new[] { waiting, flying })
            {
                _manager.SetComponentData(ship, flight);
                _manager.AddComponentData(ship, new ShipFuel(1));
                _manager.AddComponentData(ship, CollectionTests.Immense);
                _manager.AddComponent<ShipCargo>(ship);
            }
            Step((float)flight.Remaining + 5);
            Assert.AreEqual(26, _manager.GetComponentData<Orbiter>(waiting).Radius);
            Assert.AreEqual(1, _manager.GetComponentData<ShipFuel>(waiting).Remaining);
            Assert.AreEqual(44, _manager.GetComponentData<Orbiter>(flying).Radius);
            Assert.AreEqual(1 - flight.TotalDeltaV, _manager.GetComponentData<ShipFuel>(flying).Remaining, 1e-7);
            Assert.AreEqual(0, Energy(flying).Remaining);
        }

        // At 60 frames a second, at 120 times the speed and in one go.
        [UnityTest]
        public IEnumerator ATripTakesEnergyForBothBurnsHoweverLongTheSteps()
        {
            _manager.DestroyEntity(_sun);
            var flight = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(44, 0.6), Mass);
            foreach (var step in new[] { 1f / 60, 2, 5000 })
            {
                var ship = Fueled(flight, 5000);
                foreach (var frame in Until(ship, step))
                {
                    yield return frame;
                }
                var left = 5000 - 20 - flight.Remaining;
                // The last step goes on in the dark after the arrival.
                Assert.That(Energy(ship).Remaining, Is.InRange(left - step - 0.001, left + 0.001), $"{step} s");
                Assert.AreEqual(0, Energy(ship).Kept);
                Assert.AreEqual(44, _manager.GetComponentData<Orbiter>(ship).Radius);
                _manager.DestroyEntity(ship);
            }
        }

        // On the ring it is on, a ship without preparation ignites at once, also if the clock stands still just then.
        [UnityTest]
        public IEnumerator ATripPlannedWhileTheClockStandsStillPaysForBothBurns()
        {
            _manager.DestroyEntity(_sun);
            var flight = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(26, 0.6), Mass);
            Assert.IsFalse(flight.Coasting);
            foreach (var pauses in new[] { 0, 1, 3 })
            {
                var ship = Fueled(flight, 5000);
                for (var i = 0; i < pauses; i++)
                {
                    Step(0);
                }
                foreach (var frame in Until(ship, 1f / 60))
                {
                    yield return frame;
                }
                var left = 5000 - 20 - flight.Remaining;
                Assert.That(Energy(ship).Remaining, Is.InRange(left - 0.02, left + 0.001), $"{pauses} ticks of 0 s");
                Assert.AreEqual(0, Energy(ship).Kept);
                _manager.DestroyEntity(ship);

                // With too little for both it does not leave at all.
                ship = Fueled(flight, 19.9);
                for (var i = 0; i < pauses; i++)
                {
                    Step(0);
                }
                Step(1f / 60);
                Assert.AreEqual(0, _manager.GetComponentData<OrbitTransfer>(ship).Remaining, $"{pauses} ticks of 0 s");
                Assert.AreEqual(1, _manager.GetComponentData<ShipFuel>(ship).Remaining);
                _manager.DestroyEntity(ship);
            }
        }

        [UnityTest]
        public IEnumerator DarknessCannotDrainWhatIsKeptForBraking()
        {
            _manager.DestroyEntity(_sun);
            var flight = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(44, 0.6), Mass);
            foreach (var step in new[] { 1f / 60, 2 })
            {
                // Just enough to leave, then nothing but shadow.
                var ship = Fueled(flight, flight.UntilBurn + 21);
                while (_manager.GetComponentData<OrbitTransfer>(ship).UntilBurn > 2 * step ||
                    _manager.GetComponentData<OrbitTransfer>(ship).Coasting)
                {
                    Step(step);
                    if (FrameIsDue)
                    {
                        yield return null;
                    }
                }
                Assert.AreEqual(10, Energy(ship).Remaining, "Kept until the ship brakes");
                Assert.AreEqual(10, Energy(ship).Kept);
                Assert.IsTrue(Energy(ship).Powered);
                foreach (var frame in Until(ship, step))
                {
                    yield return frame;
                }
                Assert.AreEqual(0, Energy(ship).Remaining);
                Assert.AreEqual(0, Energy(ship).Kept);
                Assert.AreEqual(44, _manager.GetComponentData<Orbiter>(ship).Radius);
                Assert.AreEqual(1 - flight.TotalDeltaV, _manager.GetComponentData<ShipFuel>(ship).Remaining, 1e-7);
                _manager.DestroyEntity(ship);
            }
        }

        [Test]
        public void ManyShipsEachLeaveOnlyWithEnergyForBothBurns()
        {
            _manager.DestroyEntity(_sun);
            var flight = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(44, 0.6), Mass);
            var ships = new Entity[40];
            for (var i = 0; i < ships.Length; i++)
            {
                // From ten too little to ten too much at ignition.
                ships[i] = Fueled(flight, flight.UntilBurn + 20 + (i - 19.5) / 2);
            }
            Step((float)flight.Remaining + 5);
            for (var i = 0; i < ships.Length; i++)
            {
                var left = i >= 20;
                Assert.AreEqual(left ? 44 : 26, _manager.GetComponentData<Orbiter>(ships[i]).Radius, $"Ship {i}");
                Assert.AreEqual(left, _manager.GetComponentData<ShipFuel>(ships[i]).Remaining < 1, $"Ship {i}");
                Assert.AreEqual(!left, Energy(ships[i]).Interval.MissedLaunch, $"Ship {i}");
            }
        }

        [Test]
        public void MissingARetrogradeIgnitionKeepsTheSameAttitudeAndNextPlanAtBothSpeeds()
        {
            _manager.DestroyEntity(_sun);
            var start = new Orbiter(26);
            var goal = new Orbiter(26, 0.6);
            var plan = OrbitTransfer.PlanWithTurn(start, goal, Mass, 8, 8, 0);
            Assert.AreEqual(12, plan.UntilBurn, 1e-8);
            var ship = Fueled(plan, 1);
            Step(14);
            var fast = _manager.GetComponentData<OrbitTransfer>(ship);
            var fastOrbit = _manager.GetComponentData<Orbiter>(ship);
            Assert.IsTrue(Energy(ship).Interval.MissedLaunch);
            Assert.AreEqual(math.radians(150d), fast.Trim, 1e-8);
            Assert.AreEqual(0, fast.Remaining);
            Assert.AreEqual(14, fastOrbit.Time);
            Assert.AreEqual(1, _manager.GetComponentData<ShipFuel>(ship).Remaining);

            _manager.DestroyEntity(ship);
            ship = Fueled(plan, 1);
            for (var frame = 0; frame < 14 * 8; frame++)
            {
                Step(0.125f);
            }
            var fine = _manager.GetComponentData<OrbitTransfer>(ship);
            var fineOrbit = _manager.GetComponentData<Orbiter>(ship);
            Assert.AreEqual(fastOrbit.CurrentAngle, fineOrbit.CurrentAngle, 1e-8);
            Assert.AreEqual(fast.Attitude, fine.Attitude, 1e-8);
            var next = OrbitTransfer.PlanWithTurn(fineOrbit, goal, Mass, 8, 0, fine.Trim);
            var fastNext = OrbitTransfer.PlanWithTurn(fastOrbit, goal, Mass, 8, 0, fast.Trim);
            Assert.AreEqual(2, next.UntilBurn, 1e-8);
            Assert.AreEqual(next.Remaining, fastNext.Remaining, 1e-8);
        }

        private Entity Fueled(OrbitTransfer flight, double charge)
        {
            var ship = Ship(0, 5000, charge);
            var energy = Energy(ship);
            energy.Ignition = 10;
            _manager.SetComponentData(ship, energy);
            _manager.SetComponentData(ship, flight);
            _manager.AddComponentData(ship, new ShipFuel(1));
            _manager.AddComponentData(ship, CollectionTests.Immense);
            _manager.AddComponent<ShipCargo>(ship);
            return ship;
        }

        // Unity only gives back the memory of the jobs with a frame. Without one these tests held over 2 GB.
        private bool FrameIsDue => ++_steps % 10000 == 0;

        private IEnumerable Until(Entity ship, float step)
        {
            while (_manager.GetComponentData<OrbitTransfer>(ship).Remaining > 0)
            {
                Step(step);
                if (FrameIsDue)
                {
                    yield return null;
                }
            }
        }

        private Entity Body(float z)
        {
            var entity = _manager.CreateEntity(typeof(Orbitable));
            _manager.AddComponentData(entity, LocalTransform.FromPosition(new float3(0, 0, z)));
            _manager.AddComponentData(entity, new AstronomicalBody("Body", Mass));
            return entity;
        }

        private Entity Ship(double angle, double capacity, double? charge = null)
        {
            var ship = _manager.CreateEntity(typeof(OrbitTransfer));
            _manager.AddComponentData(ship, LocalTransform.Identity);
            _manager.AddComponentData(ship, new Orbiter(26, angle));
            _manager.AddComponentData(ship, new OrbiterPoint(_planet));
            _manager.AddComponentData(ship, new ShipEnergy(capacity, 2, 1) { Remaining = charge ?? capacity });
            return ship;
        }

        private ShipEnergy Energy(Entity ship)
        {
            return _manager.GetComponentData<ShipEnergy>(ship);
        }

        private void Step(float seconds)
        {
            _world.SetTime(new TimeData(_world.Time.ElapsedTime + seconds, seconds));
            _world.GetExistingSystem<GameInitializer>().Update(_world.Unmanaged);
            _world.GetOrCreateSystem<OrbiterPointUpdateSystem>().Update(_world.Unmanaged);
            _world.GetOrCreateSystem<SolarEnergySystem>().Update(_world.Unmanaged);
            _world.GetOrCreateSystem<OrbitingSystem>().Update(_world.Unmanaged);
        }
    }
}
