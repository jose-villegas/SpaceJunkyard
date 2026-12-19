using NUnit.Framework;
using SpaceJunkyard.Assets.Spawning;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Core;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class CollectionTests
    {
        [Test]
        public void ConcurrentTransfers_AdvanceBothShipsAndTheStationOnOneClock()
        {
            using var world = new Unity.Entities.World("Shared orbital clock");
            var manager = world.EntityManager;
            var motion = world.CreateSystem<OrbitingSystem>();
            var origin = new Orbiter(26);
            var destination = new Orbiter(44, 2);
            var station = CreateOrbiter(manager, destination);
            var first = CreateOrbiter(manager, origin);
            var second = CreateOrbiter(manager, origin);
            var flight = OrbitTransfer.Plan(origin, destination, 59721);
            flight.TimeScale = 12;
            manager.AddComponentData(first, flight);
            flight.TimeScale = 120;
            manager.AddComponentData(second, flight);
            world.SetTime(new TimeData(0.25, 0.25f));
            var previous = GameDynamics.TimeMultiplier.Data;
            try
            {
                GameDynamics.TimeMultiplier.Data = 1;
                motion.Update(world.Unmanaged);
                var expected = flight.Remaining - 30;
                Assert.AreEqual(expected, manager.GetComponentData<OrbitTransfer>(first).Remaining, 0.0001);
                Assert.AreEqual(expected, manager.GetComponentData<OrbitTransfer>(second).Remaining, 0.0001);
                Assert.AreEqual(30, manager.GetComponentData<Orbiter>(station).Time, 0.0001);
            }
            finally
            {
                GameDynamics.TimeMultiplier.Data = previous;
            }
        }

        [Test]
        public void WaitingOrder_OnlyPaysOnceAndReleasesCapacityForNewDebris()
        {
            using var world = new Unity.Entities.World("Salvage");
            var manager = world.EntityManager;
            var playback = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var spawn = world.CreateSystem<GarbageSpawnSystem>();
            var collect = world.CreateSystem<CollectionSystem>();
            var body = manager.CreateEntity();
            var patch = SetUpStation(manager, body);
            var ship = SetUpShip(manager, body, patch);
            world.SetTime(new TimeData(1, 0.1f));
            collect.Update(world.Unmanaged);
            Assert.AreEqual(CollectionPhase.Searching, manager.GetComponentData<Collector>(ship).Phase);
            spawn.Update(world.Unmanaged);
            Assert.AreEqual(2, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            var cell = manager.GetBuffer<GarbageInstanceEntry>(patch)[0].Entity;
            Assert.That(manager.GetComponentData<LocalTransform>(cell).Scale, Is.InRange(0.35f, 0.625f));
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(10, manager.GetComponentData<Collector>(ship).Cash);
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            collect.Update(world.Unmanaged);
            Assert.AreEqual(10, manager.GetComponentData<Collector>(ship).Cash);
            world.SetTime(new TimeData(2, 1));
            collect.Update(world.Unmanaged);
            playback.Update();
            Assert.AreEqual(0, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            spawn.Update(world.Unmanaged);
            collect.Update(world.Unmanaged);
            var result = manager.GetComponentData<Collector>(ship);
            Assert.AreEqual(2, manager.GetBuffer<GarbageInstanceEntry>(patch).Length);
            Assert.AreEqual(CollectionPhase.Idle, result.Phase);
            Assert.AreEqual(20, result.Cash);
        }

        private static Entity SetUpStation(EntityManager manager, Entity body)
        {
            var prefab = manager.CreateEntity(typeof(Prefab), typeof(LocalTransform));
            manager.SetComponentData(prefab, LocalTransform.FromScale(0.5f));
            manager.AddComponentData(manager.CreateEntity(), new GameAssetReference(prefab, Entity.Null));
            var patch = manager.CreateEntity();
            var ring = new PatchedOrbitAreaConfigurationEntry(Entity.Null, OrbitableAreaType.Gargabe, 42, 20, 5);
            var config = new GarbagePatchesSpawnerConfiguration(2, Vector2.one, new Vector2Int(4, 4), 5);
            manager.AddComponentData(patch, new GarbagePatch(body, config, ring, 3, 0) { IsActive = true });
            manager.AddComponentData(patch, new Orbiter(20));
            manager.AddComponentData(patch, new GarbageSpawnControl
            {
                Station = manager.CreateEntity(),
                Random = new Unity.Mathematics.Random(42)
            });
            manager.AddBuffer<GarbageInstanceEntry>(patch);
            manager.AddBuffer<OrbitalAreaBufferEntry>(body).Add(new OrbitalAreaBufferEntry(ring.OrbitableAreaType, patch));
            return patch;
        }

        private static Entity CreateOrbiter(EntityManager manager, Orbiter orbit)
        {
            var entity = manager.CreateEntity();
            manager.AddComponentData(entity, LocalTransform.Identity);
            manager.AddComponentData(entity, orbit);
            manager.AddComponentData(entity, new OrbiterPoint(new AstronomicalBody("Earth", 59721, Vector3.zero)));
            return entity;
        }

        private static Entity SetUpShip(EntityManager manager, Entity body, Entity patch)
        {
            var ship = CreateOrbiter(manager, new Orbiter(20, manager.GetComponentData<GarbagePatch>(patch).PocketAngle));
            manager.AddComponent<OrbitTransfer>(ship);
            manager.AddComponentData(ship, new Collector { Body = body, Price = 10, SecondsPerPiece = 1 });
            manager.AddComponentData(ship, new CollectRequest { Pending = true });
            return ship;
        }
    }
}
