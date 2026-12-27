using System.Collections.Generic;
using SpaceJunkyard.Assets.Spawning;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.World.Saves
{
    // Where planets and stations are, and what floats in their pockets. The scene makes them all; a save only knows them by name.
    internal sealed class SavedPlaces
    {
        private readonly EntityManager _manager;
        private readonly EntityQuery _bodies;
        private readonly EntityQuery _patches;
        private readonly EntityQuery _pockets;
        private readonly Dictionary<string, Entity> _anchors = new();

        internal SavedPlaces(EntityManager manager)
        {
            _manager = manager;
            _bodies = manager.CreateEntityQuery(typeof(AstronomicalBody), typeof(Orbiter));
            _patches = manager.CreateEntityQuery(typeof(StationId), typeof(Orbiter));
            _pockets = manager.CreateEntityQuery(typeof(StationId), typeof(GarbageSpawnControl), typeof(GarbageInstanceEntry));
        }

        // Stations and pockets come one after another in the first step after the scene has loaded.
        internal static bool AreThere(EntityManager manager)
        {
            return GameWorld.Has<GameAssetReference>(manager) && GameWorld.Has<GarbageSpawnControl>(manager) &&
                !GameWorld.Has<PatchedOrbitAreaConfigurationEntry>(manager) &&
                !GameWorld.Has<RequestGarbagePatchActivatorCheck>(manager);
        }

        internal void Restore(GameSave save)
        {
            RestoreAges(save.Ages);
            RestorePockets(save.Pockets);
        }

        internal SavedStation Name(Entity anchor)
        {
            if (!_manager.HasComponent<StationId>(anchor))
            {
                return default;
            }
            var id = _manager.GetComponentData<StationId>(anchor);
            return new SavedStation { Body = id.Body.ToString(), Ring = id.Ring, Slot = id.Slot };
        }

        // Expects the places to be restored. Null for one that is gone since an update.
        internal Entity Find(in SavedStation station)
        {
            return _anchors.TryGetValue(station.ToString(), out var anchor) ? anchor : Entity.Null;
        }

        internal SavedAge[] TakeAges()
        {
            var ages = new List<SavedAge>();
            using var bodies = _bodies.ToEntityArray(Allocator.Temp);
            foreach (var body in bodies)
            {
                ages.Add(new SavedAge
                {
                    Body = _manager.GetComponentData<AstronomicalBody>(body).Name.ToString(), Ring = SavedAge.NoRing,
                    Time = _manager.GetComponentData<Orbiter>(body).Time
                });
            }
            using var patches = _patches.ToEntityArray(Allocator.Temp);
            foreach (var patch in patches)
            {
                var id = _manager.GetComponentData<StationId>(patch);
                if (id.Slot == 0)
                {
                    ages.Add(new SavedAge
                    {
                        Body = id.Body.ToString(), Ring = id.Ring, Time = _manager.GetComponentData<Orbiter>(patch).Time
                    });
                }
            }
            return ages.ToArray();
        }

        internal SavedPocket[] TakePockets()
        {
            using var anchors = _pockets.ToEntityArray(Allocator.Temp);
            var pockets = new SavedPocket[anchors.Length];
            for (var i = 0; i < pockets.Length; i++)
            {
                var control = _manager.GetComponentData<GarbageSpawnControl>(anchors[i]);
                pockets[i] = new SavedPocket
                {
                    Station = Name(anchors[i]), Random = control.Random.state, Interval = control.Interval,
                    NextSpawnTime = control.NextSpawnTime, NextReleaseTime = control.NextReleaseTime,
                    LastActiveTime = control.LastActiveTime,
                    Cells = TakeCells(_manager.GetBuffer<GarbageInstanceEntry>(anchors[i], true))
                };
            }
            return pockets;
        }

        private SavedCell[] TakeCells(DynamicBuffer<GarbageInstanceEntry> entries)
        {
            var cells = new SavedCell[entries.Length];
            for (var i = 0; i < cells.Length; i++)
            {
                var path = _manager.GetComponentData<DebrisEjection>(entries[i].Entity);
                cells[i] = new SavedCell
                {
                    Release = path.Release, Destination = path.Destination, Rotation = path.Rotation,
                    Scale = _manager.GetComponentData<LocalTransform>(entries[i].Entity).Scale
                };
            }
            return cells;
        }

        private void RestoreAges(SavedAge[] saved)
        {
            var ages = new Dictionary<(string, int), double>();
            foreach (var age in saved)
            {
                ages[(age.Body, age.Ring)] = age.Time;
            }
            using var orbiting = _manager.CreateEntityQuery(typeof(Orbiter), typeof(OrbiterPoint));
            using var orbiters = orbiting.ToEntityArray(Allocator.Temp);
            foreach (var orbiter in orbiters)
            {
                if (TryName(orbiter, out var name) && ages.TryGetValue(name, out var time))
                {
                    var body = _manager.GetComponentData<OrbiterPoint>(orbiter).Body;
                    var orbit = _manager.GetComponentData<Orbiter>(orbiter);
                    _manager.SetComponentData(orbiter, orbit.At(time, _manager.GetComponentData<AstronomicalBody>(body).Mass));
                }
            }
        }

        private bool TryName(Entity orbiter, out (string, int) name)
        {
            if (_manager.HasComponent<StationId>(orbiter))
            {
                var id = _manager.GetComponentData<StationId>(orbiter);
                name = (id.Body.ToString(), id.Ring);
                return true;
            }
            name = default;
            if (!_manager.HasComponent<AstronomicalBody>(orbiter))
            {
                return false;
            }
            name = (_manager.GetComponentData<AstronomicalBody>(orbiter).Name.ToString(), SavedAge.NoRing);
            return true;
        }

        private void RestorePockets(SavedPocket[] saved)
        {
            using var anchors = _pockets.ToEntityArray(Allocator.Temp);
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            foreach (var anchor in anchors)
            {
                _anchors[_manager.GetComponentData<StationId>(anchor).ToString()] = anchor;
                Empty(anchor, commands);
            }
            var prefab = GameWorld.Get<GameAssetReference>(_manager).GarbagePrefab;
            foreach (var pocket in saved)
            {
                // The station may be gone since an update.
                var anchor = Find(pocket.Station);
                if (anchor != Entity.Null)
                {
                    Fill(anchor, pocket, prefab, commands);
                }
            }
            commands.Playback(_manager);
        }

        // As new. A station that the saved game did not have starts like that.
        private void Empty(Entity anchor, EntityCommandBuffer commands)
        {
            var cells = _manager.GetBuffer<GarbageInstanceEntry>(anchor);
            foreach (var cell in cells)
            {
                commands.DestroyEntity(cell.Entity);
            }
            cells.Clear();
            var control = _manager.GetComponentData<GarbageSpawnControl>(anchor);
            control.Interval = control.NextSpawnTime = control.NextReleaseTime = control.LastActiveTime = 0;
            _manager.SetComponentData(anchor, control);
        }

        private void Fill(Entity anchor, SavedPocket pocket, Entity prefab, EntityCommandBuffer commands)
        {
            var control = _manager.GetComponentData<GarbageSpawnControl>(anchor);
            control.Random.state = pocket.Random;
            control.Interval = pocket.Interval;
            control.NextSpawnTime = pocket.NextSpawnTime;
            control.NextReleaseTime = pocket.NextReleaseTime;
            control.LastActiveTime = pocket.LastActiveTime;
            _manager.SetComponentData(anchor, control);
            var origin = _manager.GetComponentData<LocalTransform>(control.Station).Position;
            var duration = _manager.GetComponentData<GarbagePatch>(anchor).SpawnConfiguration.DriftSeconds;
            foreach (var cell in pocket.Cells)
            {
                GarbageInstanceEntry.Add(commands, prefab, anchor, cell.Scale, new DebrisEjection
                {
                    Release = cell.Release, Duration = duration, Origin = origin, Destination = cell.Destination,
                    Rotation = cell.Rotation
                });
            }
        }
    }
}
