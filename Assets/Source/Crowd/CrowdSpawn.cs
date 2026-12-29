#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace SpaceJunkyard.Crowd
{
    [UpdateAfter(typeof(GarbagePatchActivatorSystem))]
    [UpdateBefore(typeof(GarbageSpawnSystem))]
    [UpdateBefore(typeof(ClayShipSystem))]
    internal partial class CrowdSpawn : SystemBase
    {
        private FleetClay _clay;

        protected override void OnCreate()
        {
            RequireForUpdate<CrowdSpec>();
            RequireForUpdate<ShipSlip>();
            RequireForUpdate<GarbageSpawnControl>();
        }

        protected override void OnDestroy() => _clay?.Dispose();

        protected override void OnUpdate()
        {
            var run = SystemAPI.GetSingleton<CrowdSpec>();
            var slip = SystemAPI.GetSingleton<ShipSlip>();
            var first = SystemAPI.GetSingleton<ShipSelection>().Ship;
            using var pockets = SystemAPI.QueryBuilder().WithAll<GarbageSpawnControl, GarbagePatch, StationId>().Build()
                .ToEntityArray(Allocator.Temp);
            if (_clay == null)
            {
                SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.Paused = true;
                SystemAPI.GetSingletonRW<Ledger>().ValueRW.Cheated = true;
                Prepare(EntityManager, run, pockets);
                _clay = new FleetClay(new GameSave { Designs = new[] { new SavedDesign { Blueprint = Design(run.Heavy) } } });
            }
            _clay.Update();
            if (!_clay.Ready)
            {
                return;
            }
            var blueprint = _clay.Save.Designs[0].Blueprint;
            if (!blueprint.TryDerive(GameStore.Catalog, out var specs, out var problem))
            {
                throw new InvalidOperationException(problem);
            }
            var reach = ShipClay.FlightReach(ShipClay.Build(blueprint));
            var debris = Fingerprint(EntityManager, run, pockets, out var near);
            var triangles = 0u;
            var fingerprint = Fleet(EntityManager, run, slip, first, near, ship =>
            {
                specs.Outfit(EntityManager, ship, blueprint.Name);
                ShipDesign.Store(EntityManager, ship, blueprint, specs.Price, reach, burnSeconds: specs.BurnSeconds);
                var mesh = _clay.Copy(0);
                triangles = mesh.GetIndexCount(0) / 3;
                ClayShipSystem.Fit(EntityManager, ship, mesh, null);
            });
            CrowdFlight.Frame(run.View, reach, -near.CalculateCurrentEllipticalPosition(default));
            Debug.Log($"SJ_CROWD_READY seed={run.Seed} ships={run.Ships} stations={run.Stations} pieces={run.Pieces} " +
                $"parts={blueprint.Parts.Count} hull_triangles={triangles} fingerprint={fingerprint ^ debris:x8}");
            _clay.Dispose();
            _clay = null;
            SystemAPI.GetSingletonRW<Ledger>().ValueRW.LastShip = run.Ships;
            SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.Paused = false;
            Enabled = false;
        }

        internal static void Prepare(EntityManager manager, CrowdSpec run, NativeArray<Entity> pockets)
        {
            foreach (var pocket in pockets)
            {
                var control = manager.GetComponentData<GarbageSpawnControl>(pocket);
                manager.SetComponentData(pocket, run.Pocket(manager.GetComponentData<GarbagePatch>(pocket), ref control));
                manager.SetComponentData(pocket, control);
            }
        }

        internal static uint Fingerprint(EntityManager manager, CrowdSpec run, NativeArray<Entity> pockets, out Orbiter near)
        {
            near = default;
            var fingerprint = 0u;
            var total = 0;
            foreach (var pocket in pockets)
            {
                var patch = manager.GetComponentData<GarbagePatch>(pocket);
                var slot = patch.PatchIndex;
                if (slot == 0)
                {
                    near = patch.PocketOrbit(manager.GetComponentData<Orbiter>(pocket)).Offset(0.06);
                }
                foreach (var cell in manager.GetBuffer<GarbageInstanceEntry>(pocket, true))
                {
                    var path = manager.GetComponentData<DebrisEjection>(cell.Entity);
                    var size = manager.GetComponentData<LocalTransform>(cell.Entity).Scale;
                    fingerprint ^= math.hash(new uint4(math.hash(path.Destination), math.hash(path.Rotation.value), math.asuint(size), (uint)slot));
                    total++;
                }
            }
            if (pockets.Length != run.Stations || total != run.Pieces || near.Radius == 0)
            {
                throw new InvalidOperationException($"Crowded flight populated {pockets.Length} stations and {total} pieces.");
            }
            return fingerprint;
        }

        internal static uint Fleet(EntityManager manager, CrowdSpec run, ShipSlip slip, Entity first, Orbiter near, Action<Entity> dress)
        {
            var random = new Random(math.hash(new int2(run.Seed, -1)) | 1);
            var fingerprint = 0u;
            for (var i = 0; i < run.Ships; i++)
            {
                var orbit = i == 0 ? near : new Orbiter(46 + i % 6 * 7,
                    (i / 6 + random.NextDouble(0, 0.15)) * math.PI2_DBL / ((run.Ships + 5) / 6));
                var ship = i == 0 ? first : slip.Build(manager, orbit, i + 1);
                manager.SetComponentData(ship, orbit);
                dress(ship);
                fingerprint ^= math.hash(new double2(orbit.Radius, orbit.CurrentAngle));
            }
            return fingerprint;
        }

        private static ShipBlueprint Design(bool heavy)
        {
            var ship = new ShipBlueprint { Name = "Crowd", Version = ShipBlueprint.CurrentVersion };
            void Add(string id, float x, float y, float z, Quaternion rotation) =>
                ship.Parts.Add(new ShipPart { Id = id, Position = new Vector3(x, y, z), Rotation = rotation });
            Add("hull.command", 0, 0, 0, Quaternion.identity);
            Add("drive.booster", 0.55f, -0.13f, 1.84f, Quaternion.Euler(90, 0, 0));
            Add("drive.booster", 0.55f, -0.13f, -1.84f, Quaternion.Euler(-90, 0, 0));
            Add("tank.standard", -0.2f, -0.89f, 0, Quaternion.Euler(180, 0, 0));
            Add("solar.wing", -1.3f, -0.14f, 1.27f, Quaternion.Euler(90, 0, 0));
            Add("solar.wing", -1.3f, -0.14f, -1.27f, new Quaternion(0, 0.70710678f, -0.70710678f, 0));
            Add("collector.scoop", -2.25f, -0.45f, 0, Quaternion.identity);
            Add("hold.standard", 2.1f, -0.14f, 0, Quaternion.identity);
            for (var i = 0; heavy && i < 52; i++)
            {
                Add("frame.beam", (i / 13 - 1.5f) * 2.3f, 0.55f, (i % 13 - 6) * 0.35f, Quaternion.identity);
            }
            return ship;
        }
    }
}
#endif
