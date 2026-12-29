using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence;
using SpaceJunkyard.Assets.Spawning;
using SpaceJunkyard.Crowd;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public sealed class CrowdFlightTests
    {
        [Test]
        public void SeedRepeatsTheRequestedCrowd()
        {
            var run = new CrowdSpec { Ships = 50, Stations = 18, Pieces = 2000, Seed = 47 };
            var first = Populate(run);
            Assert.That(Populate(run), Is.EqualTo(first));
            run.Seed++;
            Assert.That(Populate(run), Is.Not.EqualTo(first));
        }

        [Test]
        public async Task CrowdNeverOpensThePlayersStores()
        {
            const string preference = "test.crowd.setting";
            var disk = new MemoryBackend();
            await disk.WriteAsync(AutoSlot.Name, new byte[] { 47 }, null);
            GameStore.Use(disk);
            var own = GameStore.Own;
            var previous = CrowdFlight.Run;
            var usual = Path.Combine(Application.persistentDataPath, "Ships", "draft.json");
            Preferences.Store.SetInt(preference, 47);
            try
            {
                Assert.That(CrowdFlight.DraftPath(usual), Is.EqualTo(usual));
                CrowdFlight.Run = new CrowdSpec();
                Assert.That((await GameStore.Auto.LoadAsync(null)).State, Is.EqualTo(StoredState.None));
                Assert.That(await GameStore.Auto.PrepareAsync(null), Is.Null);
                Assert.That(GameStore.Own, Is.Not.SameAs(own));
                // Pause, focus loss and quit in flight all call SaveNow.
                using var world = new Unity.Entities.World("Crowd storage");
                world.GetOrCreateSystem<GameInitializer>();
                world.EntityManager.CreateSingleton(new SpaceJunkyard.World.Garbage.ShipSelection());
                var autosave = world.GetOrCreateSystemManaged<AutoSaveSystem>();
                autosave.Update();
                autosave.SaveNow();
                GameStore.Flush();

                Assert.That(Preferences.Store.GetInt(preference, 21), Is.EqualTo(21));
                Preferences.Store.SetInt(preference, 7);
                Preferences.Store.Save();
                var draft = CrowdFlight.DraftPath(usual);
                Assert.That(draft, Does.StartWith(Application.temporaryCachePath));
                Assert.That(draft, Is.Not.EqualTo(usual));
                Assert.That((await disk.ReadAsync(AutoSlot.Name, false)).Bytes, Is.EqualTo(new byte[] { 47 }));
            }
            finally
            {
                CrowdFlight.Run = previous;
                GameStore.Use(new MemoryBackend());
            }
            Assert.That(Preferences.Store.GetInt(preference, 0), Is.EqualTo(47));
        }

        private static (uint Fleet, uint Debris) Populate(CrowdSpec run)
        {
            using var world = new Unity.Entities.World("Crowd");
            var manager = world.EntityManager;
            var body = manager.CreateEntity();
            manager.AddComponentData(body, new AstronomicalBody("Earth", 1));
            manager.AddComponentData(body, LocalTransform.Identity);
            manager.AddComponentData(body, new GarbagePatchesSpawnerConfiguration());
            manager.AddBuffer<OrbitalAreaBufferEntry>(body);
            manager.AddBuffer<PatchedOrbitAreaConfigurationEntry>(body)
                .Add(new PatchedOrbitAreaConfigurationEntry(body, OrbitableAreaType.Gargabe, 72, 44, 5, 9));

            var prefab = manager.CreateEntity(typeof(Prefab));
            manager.AddComponentData(prefab, LocalTransform.Identity);
            var assets = manager.CreateSingleton(new GameAssetReference(prefab, prefab));
            manager.AddBuffer<StationPrefab>(assets).Add(new StationPrefab { Value = prefab });
            manager.CreateSingleton(run);
            manager.CreateSingleton(new GameDynamics());
            world.GetOrCreateSystem<OrbitalPatchInstancingSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<GarbagePatchActivatorSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            using var pocketsQuery = manager.CreateEntityQuery(typeof(GarbageSpawnControl));
            using var pockets = pocketsQuery.ToEntityArray(Allocator.Temp);
            var debris = CrowdSpawn.Fingerprint(manager, run, pockets, out var near);
            using var pieces = manager.CreateEntityQuery(typeof(DebrisEjection));
            Assert.That(pockets.Length, Is.EqualTo(run.Stations));
            Assert.That(pieces.CalculateEntityCount(), Is.EqualTo(run.Pieces));
            foreach (var pocket in pockets)
            {
                Assert.That(manager.GetBuffer<GarbageInstanceEntry>(pocket).Length, Is.InRange(111, 112));
                Assert.That(manager.Exists(manager.GetComponentData<GarbageSpawnControl>(pocket).Station), Is.True);
            }
            var slip = new ShipSlip { Prefab = prefab, Body = body };
            var first = slip.Build(manager, near, 1);
            var fleet = CrowdSpawn.Fleet(manager, run, slip, first, near, _ => { });
            using var ships = manager.CreateEntityQuery(typeof(ShipNumber));
            Assert.That(ships.CalculateEntityCount(), Is.EqualTo(run.Ships));
            return (fleet, debris);
        }
    }
}
