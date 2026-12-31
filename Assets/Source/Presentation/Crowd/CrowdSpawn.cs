#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace SpaceJunkyard.Presentation.Crowd
{
    [DisableAutoCreation]
    [UpdateAfter(typeof(GarbagePatchActivatorSystem))]
    [UpdateBefore(typeof(GarbageSpawnSystem))]
    internal partial class CrowdSpawn : SystemBase
    {
        private FleetClay _clay;
        private string _ready;
        private Camera _camera;
        private Pose _lastView;
        private double _deadline;
        private Orbiter _near;
        private float _reach;

        protected override void OnCreate()
        {
            RequireForUpdate<CrowdSpec>();
            RequireForUpdate<ShipSlip>();
            RequireForUpdate<GarbageSpawnControl>();
        }

        protected override void OnDestroy() => _clay?.Dispose();

        protected override void OnUpdate()
        {
            try
            {
                var run = SystemAPI.GetSingleton<CrowdSpec>();
                if (_ready == null)
                {
                    Populate(run);
                }
                else
                {
                    WaitForScene(run);
                }
            }
            catch (Exception problem)
            {
                Debug.LogError($"SJ_CROWD_ERROR Setup failed: {problem.Message}");
                Finish();
            }
        }

        private void Populate(CrowdSpec run)
        {
            var slip = SystemAPI.GetSingleton<ShipSlip>();
            var first = SystemAPI.GetSingleton<ShipSelection>().Ship;
            using var pockets = SystemAPI.QueryBuilder().WithAll<GarbageSpawnControl, GarbagePatch, StationId>().Build()
                .ToEntityArray(Allocator.Temp);
            if (_clay == null)
            {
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
            _reach = ShipClay.FlightReach(ShipClay.Build(blueprint));
            var debris = Fingerprint(EntityManager, run, pockets, _reach, out _near);
            var triangles = 0u;
            var fingerprint = Fleet(EntityManager, run, slip, first, _near, ship =>
            {
                specs.Outfit(EntityManager, ship, blueprint.Name);
                ShipDesign.Store(EntityManager, ship, blueprint, specs.Price, _reach, burnSeconds: specs.BurnSeconds);
                var mesh = _clay.Copy(0);
                triangles = mesh.GetIndexCount(0) / 3;
                ClayShipSystem.Fit(EntityManager, ship, mesh, null, _clay.Drive(0));
            });
            _ready = $"SJ_CROWD_READY seed={run.Seed} ships={run.Ships} stations={run.Stations} pieces={run.Pieces} " +
                $"parts={blueprint.Parts.Count} hull_triangles={triangles} fingerprint={fingerprint ^ debris:x8}";
            _clay.Dispose();
            _clay = null;
            SystemAPI.GetSingletonRW<Ledger>().ValueRW.LastShip = run.Ships;
            // Settle the stock ejection paths at a fixed age without advancing any orbit.
            ref var clock = ref SystemAPI.GetSingletonRW<GameDynamics>().ValueRW;
            clock.Resume(0.125);
            clock.Paused = true;
            _deadline = UnityEngine.Time.realtimeSinceStartupAsDouble + 30;
        }

        private void WaitForScene(CrowdSpec run)
        {
            if (UnityEngine.Time.realtimeSinceStartupAsDouble > _deadline)
            {
                throw new TimeoutException("Clay, debris or camera did not settle.");
            }
            if (!SystemAPI.QueryBuilder().WithAll<DebrisEjection>().Build().IsEmpty ||
                SystemAPI.QueryBuilder().WithAll<OwnedClay, RenderBounds>().Build().CalculateEntityCount() != run.Ships)
            {
                return;
            }
            var camera = _camera != null ? _camera : Camera.main;
            if (camera == null || camera.GetComponentInParent<CameraTracker>().Gliding)
            {
                return;
            }
            if (_camera == null)
            {
                CrowdFlight.Frame(camera, run.View, _reach, -_near.CalculateCurrentEllipticalPosition(default));
                _camera = camera;
                return;
            }
            var pose = new Pose(camera.transform.position, camera.transform.rotation);
            var atRest = (pose.position - _lastView.position).sqrMagnitude < 1e-8f &&
                Quaternion.Angle(pose.rotation, _lastView.rotation) < 0.01f;
            _lastView = pose;
            if (atRest)
            {
                Debug.Log(_ready);
                Finish();
            }
        }

        private void Finish()
        {
            Enabled = false;
            _clay?.Dispose();
            _clay = null;
            CrowdFlight.Finish(EntityManager);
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

        internal static uint Fingerprint(EntityManager manager, CrowdSpec run, NativeArray<Entity> pockets, float reach, out Orbiter near)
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
                    near = Near(patch, manager.GetComponentData<Orbiter>(pocket), reach);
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

        internal static Orbiter Near(GarbagePatch patch, Orbiter station, float reach)
        {
            var ring = patch.PatchedOrbitConfiguration;
            // Room for the stock station hull and the ship, including a margin for its wings.
            var clearance = 2 + math.max(1.4f, reach);
            double AngleFor(double distance) => 2 * math.asin(distance / (2 * station.Radius));
            var gap = math.ceil((double)ring.PatchCount / ring.StationCount) * math.PI2_DBL / ring.PatchCount;
            var limit = AngleFor(clearance);
            if (gap < 2 * limit && ring.StationCount > 1)
            {
                throw new InvalidOperationException("The selected ship does not fit between stations.");
            }
            var beyondPocket = -patch.PocketAngle + AngleFor(2);
            return station.Offset(-math.clamp(beyondPocket, limit, gap - limit));
        }

        internal static uint Fleet(EntityManager manager, CrowdSpec run, ShipSlip slip, Entity first, Orbiter near, Action<Entity> dress)
        {
            var random = new Random(math.hash(new int2(run.Seed, -1)) | 1);
            var fingerprint = 0u;
            for (var i = 0; i < run.Ships; i++)
            {
                var orbit = i == 0 ? near : new Orbiter(50 + i % 6 * 7,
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
