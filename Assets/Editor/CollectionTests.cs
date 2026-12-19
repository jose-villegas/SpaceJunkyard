using NUnit.Framework;
using SpaceJunkyard.Assets.Spawning;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class CollectionTests
    {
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
            var ship = CreateOrbiter(manager, body, new Orbiter(26, 0.88));
            manager.AddComponent<OrbitTransfer>(ship);
            manager.AddComponentData(ship, new Collector { BurnSeconds = 8 });
            manager.AddComponentData(ship, new CollectRequest { Pending = true });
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
            var ship = CreateOrbiter(manager, body, new Orbiter(44));
            manager.AddComponent<OrbitTransfer>(ship);
            manager.AddComponent<Collector>(ship);
            manager.AddComponent<CollectRequest>(ship);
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
                Assert.AreEqual(new Orbiter(44).Period(59721) * 2 / 3 + 8, flight.Remaining, 0.001);
                manager.GetBuffer<GarbageInstanceEntry>(anchor).Add(cell);
            }
        }

        [Test]
        public void Collect_WaitsForTheReferencedBodyToReturn()
        {
            using var world = new Unity.Entities.World("Paused request");
            var manager = world.EntityManager;
            var body = CreateRing(world);
            var ship = CreateOrbiter(manager, body, new Orbiter(26));
            manager.AddComponent<OrbitTransfer>(ship);
            manager.AddComponentData(ship, new Collector { BurnSeconds = 8 });
            manager.AddComponentData(ship, new CollectRequest { Pending = true });
            var collect = world.CreateSystem<CollectionSystem>();
            manager.AddComponent<Disabled>(body);
            StepOrbits(world, 1);
            collect.Update(world.Unmanaged);
            Assert.IsTrue(manager.GetComponentData<CollectRequest>(ship).Pending);
            Assert.AreEqual(Entity.Null, manager.GetComponentData<Collector>(ship).Target);
            manager.RemoveComponent<Disabled>(body);
            StepOrbits(world, 1);
            collect.Update(world.Unmanaged);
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
        public void Collect_TwoShipsLeaveLaterArrivalsForAnotherOrder()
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
            var inbound = manager.GetBuffer<GarbageInstanceEntry>(patch)[2].Entity;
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
                Assert.AreEqual(10, order.Cash);
                Assert.AreEqual(CollectionPhase.Idle, order.Phase);
            }
            Assert.AreEqual(inbound, manager.GetBuffer<GarbageInstanceEntry>(patch)[0].Entity);
        }

        [Test]
        public void Collect_SkipsUnavailableCellsWithoutPayingForThem()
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
            Assert.AreEqual(0, manager.GetComponentData<Collector>(ship).Cash);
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
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            Assert.AreEqual(CollectionPhase.Searching, manager.GetComponentData<Collector>(ship).Phase);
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
            query.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 30;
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
        public void WaitingOrder_OnlyPaysOnceAndReleasesCapacityForNewDebris()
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
            Assert.AreEqual(CollectionPhase.Searching, manager.GetComponentData<Collector>(ship).Phase);
            spawn.Update(world.Unmanaged);
            Assert.AreEqual(2, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            var cell = manager.GetBuffer<GarbageInstanceEntry>(patch)[0].Entity;
            Assert.That(manager.GetComponentData<LocalTransform>(cell).Scale, Is.InRange(0.35f, 0.625f));
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(0, manager.GetComponentData<Collector>(ship).Cash, "Cells in transit cannot pay out");
            Assert.AreEqual(CollectionPhase.WaitingForDebris, manager.GetComponentData<Collector>(ship).Phase);
            world.SetTime(new TimeData(11, 10));
            clock.Update(world.Unmanaged);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(10, manager.GetComponentData<Collector>(ship).Cash);
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            collect.Update(world.Unmanaged);
            Assert.AreEqual(10, manager.GetComponentData<Collector>(ship).Cash);
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            query.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = 10;
            world.SetTime(new TimeData(11.1, 0.1f));
            clock.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(0, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            var result = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(2, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            Assert.AreEqual(CollectionPhase.Idle, result.Phase);
            Assert.AreEqual(20, result.Cash);
            var fresh = manager.GetBuffer<GarbageInstanceEntry>(patch)[0].Entity;
            Assert.Greater(manager.GetComponentData<LocalTransform>(fresh).Position.x, -3,
                "A full pocket must not accumulate releases from the distant past");
        }

        [Test]
        public void Collect_OnlyClaimsCellsSettledWhenPickupBegins()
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
            Assert.AreEqual(CollectionPhase.Idle, order.Phase);
            Assert.AreEqual(10, order.Cash);
            Assert.AreEqual(1, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
        }

        private static Entity CreateRing(Unity.Entities.World world)
        {
            var manager = world.EntityManager;
            var prefab = manager.CreateEntity(typeof(Prefab), typeof(LocalTransform));
            manager.SetComponentData(prefab, LocalTransform.Identity);
            var assets = manager.CreateSingleton(new GameAssetReference(prefab, prefab));
            manager.AddBuffer<StationPrefab>(assets).Add(new StationPrefab { Value = prefab });
            var body = CreateBody(manager, 0);
            manager.AddComponentData(body, new GarbagePatchesSpawnerConfiguration(1, Vector2.one, Vector2Int.one, 1));
            manager.AddBuffer<OrbitalAreaBufferEntry>(body);
            var ring = new PatchedOrbitAreaConfigurationEntry(body, OrbitableAreaType.Gargabe, 72, 44, 5, 9);
            manager.AddBuffer<PatchedOrbitAreaConfigurationEntry>(body).Add(ring);
            world.CreateSystem<GameInitializer>().Update(world.Unmanaged);
            world.CreateSystem<OrbitalPatchInstancingSystem>().Update(world.Unmanaged);
            world.CreateSystem<GarbagePatchActivatorSystem>().Update(world.Unmanaged);
            world.CreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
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

        private static void StepOrbits(Unity.Entities.World world, float delta)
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

        private static Entity CreateBody(EntityManager manager, float x)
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
            var ship = CreateOrbiter(manager, body, new Orbiter(20, manager.GetComponentData<GarbagePatch>(patch).PocketAngle));
            manager.AddComponent<OrbitTransfer>(ship);
            manager.AddComponentData(ship, new Collector { Price = 10, SecondsPerPiece = 1 });
            manager.AddComponentData(ship, new CollectRequest { Pending = true });
            return ship;
        }
    }
}
