using NUnit.Framework;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.Tests
{
    public class SolarEnergyTests
    {
        private const float Mass = 59721;
        private Unity.Entities.World _world;
        private EntityManager _manager;
        private Entity _sun;
        private Entity _planet;

        [SetUp]
        public void SetUp()
        {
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
            }
            Step((float)flight.Remaining + 5);
            Assert.AreEqual(26, _manager.GetComponentData<Orbiter>(waiting).Radius);
            Assert.AreEqual(1, _manager.GetComponentData<ShipFuel>(waiting).Remaining);
            Assert.AreEqual(44, _manager.GetComponentData<Orbiter>(flying).Radius);
            Assert.AreEqual(1 - flight.TotalDeltaV, _manager.GetComponentData<ShipFuel>(flying).Remaining, 1e-9);
            Assert.AreEqual(0, Energy(flying).Remaining);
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
