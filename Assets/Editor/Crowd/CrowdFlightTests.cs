using System.Threading.Tasks;
using NUnit.Framework;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Crowd;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.Tests.Crowd
{
    public sealed class CrowdFlightTests
    {
        [Test]
        public void SeedRepeatsTheRequestedCrowd()
        {
            var tiers = new[] { (10, 9, 500), (50, 18, 2000), (200, 36, 5000) };
            foreach (var (ships, stations, pieces) in tiers)
            {
                var run = new CrowdSpec { Ships = ships, Stations = stations, Pieces = pieces, Seed = 47 };
                var first = Populate(run, 1f / 60);
                Assert.That(Populate(run, 0.1f), Is.EqualTo(first));
                if (ships == 10)
                {
                    run.Seed++;
                    Assert.That(Populate(run, 1f / 60), Is.Not.EqualTo(first));
                }
            }
        }

        [Test]
        public async Task CrowdNeverOpensThePlayersStores()
        {
            const string preference = "test.crowd.setting";
            var disk = new MemoryBackend();
            await disk.WriteAsync(AutoSlot.Name, new byte[] { 47 }, null);
            GameStore.Use(disk);
            var own = GameStore.Own;
            var preferences = Preferences.Store;
            preferences.SetInt(preference, 47);
            try
            {
                CrowdFlight.IsolateStores();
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
                Assert.That(Preferences.Store.GetInt("SpaceJunkyard.Panel.Fleet.usual", (int)PanelSize.Open),
                    Is.EqualTo((int)PanelSize.Icon));
                Preferences.Store.SetInt(preference, 7);
                Preferences.Store.Save();
                Assert.That((await disk.ReadAsync(AutoSlot.Name, false)).Bytes, Is.EqualTo(new byte[] { 47 }));
            }
            finally
            {
                Preferences.Store = preferences;
                GameStore.Use(new MemoryBackend());
            }
            Assert.That(Preferences.Store.GetInt(preference, 0), Is.EqualTo(47));
        }

        private static (uint Fleet, uint Debris) Populate(CrowdSpec run, float firstFrame)
        {
            using var world = new Unity.Entities.World("Crowd");
            var manager = world.EntityManager;
            var body = manager.CreateEntity();
            manager.AddComponentData(body, new AstronomicalBody("Earth", 1));
            manager.AddComponentData(body, new Orbitable { Mass = 1 });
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
            var clock = world.GetOrCreateSystem<GameInitializer>();
            CrowdFlight.HoldClock(manager);
            world.SetTime(new TimeData(firstFrame, firstFrame));
            clock.Update(world.Unmanaged);
            Assert.That(GameWorld.Get<GameDynamics>(manager).ElapsedTime, Is.Zero);
            world.GetOrCreateSystemManaged<CrowdRing>().Update();
            world.GetOrCreateSystem<OrbitalPatchInstancingSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<GarbagePatchActivatorSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<OrbitingSystem>().Update(world.Unmanaged);
            using var pocketsQuery = manager.CreateEntityQuery(typeof(GarbageSpawnControl));
            using var pockets = pocketsQuery.ToEntityArray(Allocator.Temp);
            CrowdSpawn.Prepare(manager, run, pockets);
            world.GetOrCreateSystem<GarbageSpawnSystem>().Update(world.Unmanaged);
            const float reach = 1.4f;
            var debris = CrowdSpawn.Fingerprint(manager, run, pockets, reach, out var near);
            using var pieces = manager.CreateEntityQuery(typeof(DebrisEjection));
            Assert.That(pockets.Length, Is.EqualTo(run.Stations));
            Assert.That(pieces.CalculateEntityCount(), Is.EqualTo(run.Pieces));
            foreach (var pocket in pockets)
            {
                var perPocket = run.Pieces / run.Stations;
                Assert.That(manager.GetBuffer<GarbageInstanceEntry>(pocket).Length, Is.InRange(perPocket, perPocket + 1));
                Assert.That(manager.Exists(manager.GetComponentData<GarbageSpawnControl>(pocket).Station), Is.True);
                var station = manager.GetComponentData<Orbiter>(pocket);
                Assert.That(station.Time, Is.Zero);
                Assert.That(near.Distance(station), Is.GreaterThanOrEqualTo(3.399));
                var patch = manager.GetComponentData<GarbagePatch>(pocket);
                var slots = System.Math.Max(72, 5 * run.Stations);
                Assert.That(patch.PatchedOrbitConfiguration.PatchCount, Is.EqualTo(slots));
                if (patch.PatchIndex == 0)
                {
                    Assert.That(near.Distance(patch.PocketOrbit(station)), Is.InRange(1.0, 2.01));
                    if (run.Stations == 9)
                    {
                        Assert.That(patch.PocketOrbit(station).Distance(station), Is.EqualTo(7.67).Within(0.01));
                    }
                }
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
