using SpaceJunkyard.Assets.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Garbage.Spawning
{
    [UpdateAfter(typeof(GarbagePatchActivatorSystem))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct GarbageSpawnSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameAssetReference>();
            state.RequireForUpdate<GarbageSpawnControl>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var prefab = SystemAPI.GetSingleton<GameAssetReference>().GarbagePrefab;
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var now = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;
            var emitter = new Emitter
            {
                Commands = commands,
                Prefab = prefab,
                Scale = SystemAPI.GetComponent<LocalTransform>(prefab).Scale
            };

            foreach (var (patch, timer, instances, entity) in SystemAPI
                         .Query<RefRO<GarbagePatch>, RefRW<GarbageSpawnControl>, DynamicBuffer<GarbageInstanceEntry>>()
                         .WithEntityAccess())
            {
                ref var control = ref timer.ValueRW;
                if (now < control.NextSpawnTime && control.NextReleaseTime <= control.LastActiveTime)
                {
                    continue;
                }

                var config = patch.ValueRO.SpawnConfiguration;
                if (!patch.ValueRO.IsActive || SystemAPI.HasComponent<Disabled>(control.Station) ||
                    !SystemAPI.TryGetComponent<LocalTransform>(control.Station, out var station))
                {
                    CancelQueued(ref control, config.DriftSeconds, instances, commands);
                    SkipMissedIntervals(ref control, now);
                    continue;
                }

                control.LastActiveTime = now;
                var remaining = config.SpawnLimit - instances.Length;
                if (remaining > 0 && now >= control.NextSpawnTime)
                {
                    // Stations and their debris share the rotating patch's local frame.
                    emitter.Origin = station.Position;
                    emitter.Anchor = entity;
                    emitter.EmitDue(ref control, patch.ValueRO, now, remaining);
                }
                SkipMissedIntervals(ref control, now);
            }

            // Make the new children available to the transform group in their first visible frame.
            if (!commands.IsEmpty)
            {
                commands.Playback(state.EntityManager);
            }
            new EjectionJob { Now = now }.ScheduleParallel();
        }

        private static void CancelQueued(ref GarbageSpawnControl control, float duration,
            DynamicBuffer<GarbageInstanceEntry> cells, EntityCommandBuffer commands)
        {
            // Compare against the last active tick, even when fast-forward crosses several releases.
            var cutoff = control.LastActiveTime + duration;
            while (!cells.IsEmpty && cells[cells.Length - 1].ReadyAt > cutoff)
            {
                var last = cells.Length - 1;
                commands.DestroyEntity(cells[last].Entity);
                cells.RemoveAt(last);
            }
            control.NextReleaseTime = 0;
        }

        private static void SkipMissedIntervals(ref GarbageSpawnControl control, double now)
        {
            // Even if pickup frees space this frame, a full pocket cannot bank overdue batches.
            if (control.NextSpawnTime <= now && control.Interval > 0)
            {
                var missed = math.floor((now - control.NextSpawnTime) / control.Interval) + 1;
                control.NextSpawnTime += missed * control.Interval;
            }
        }

        private struct Emitter
        {
            public EntityCommandBuffer Commands;
            public Entity Prefab;
            public float Scale;
            public Entity Anchor;
            public float3 Origin;

            public void EmitDue(ref GarbageSpawnControl control, in GarbagePatch patch, double now, int remaining)
            {
                var config = patch.SpawnConfiguration;
                var center = patch.PocketCenter;
                var spread = patch.PatchSize * 0.9f;
                if (control.NextSpawnTime == 0)
                {
                    control.Interval = math.max(0.01f, control.Random.NextFloat(config.SpawnRate.x, config.SpawnRate.y));
                    control.NextSpawnTime = now + control.Interval;
                    Emit(ref control, config, center, spread, now, math.min(config.InitialCount, remaining));
                    return;
                }

                // Consume each batch's random draws in the same order at every simulation speed.
                var range = config.SpawnCountValues;
                while (remaining > 0 && control.NextSpawnTime <= now)
                {
                    var count = math.min(remaining, control.Random.NextInt(range.x, math.max(range.x, range.y)));
                    Emit(ref control, config, center, spread, control.NextSpawnTime, count);
                    remaining -= count;
                    control.NextSpawnTime += control.Interval;
                }
            }

            private void Emit(ref GarbageSpawnControl control, in GarbagePatchesSpawnerConfiguration config,
                float3 center, float spread, double due, int count)
            {
                for (var i = 0; i < count; i++)
                {
                    var release = math.max(due, control.NextReleaseTime);
                    control.NextReleaseTime = release + config.ReleaseSpacing;
                    var offset = control.Random.NextFloat2Direction() * math.sqrt(control.Random.NextFloat());
                    var rotation = control.Random.NextQuaternionRotation();
                    var scale = Scale * control.Random.NextFloat(0.7f, 1.25f);
                    var spawn = Commands.Instantiate(Prefab);
                    Commands.SetComponent(spawn, LocalTransform.FromPositionRotationScale(Origin, rotation, scale));
                    Commands.AddComponent(spawn, new Parent { Value = Anchor });
                    Commands.AddComponent(spawn, new DebrisEjection
                    {
                        Release = release,
                        Duration = config.DriftSeconds,
                        Origin = Origin,
                        Destination = center + new float3(offset.x, 0, offset.y) * spread,
                        Rotation = rotation
                    });
                    Commands.AppendToBuffer(Anchor, new GarbageInstanceEntry(spawn, release + config.DriftSeconds));
                }
            }
        }

        [BurstCompile]
        private partial struct EjectionJob : IJobEntity
        {
            public double Now;

            // Share the writable handle with the enable bit so the job has no aliasing read handle.
            public void Execute(ref LocalTransform transform, RefRW<DebrisEjection> data, EnabledRefRW<DebrisEjection> active)
            {
                ref readonly var flight = ref data.ValueRO;
                var age = Now - flight.Release;
                if (age <= 0)
                {
                    return;
                }
                if (age >= flight.Duration)
                {
                    transform.Position = flight.Destination;
                    transform.Rotation = flight.Rotation;
                    active.ValueRW = false;
                    return;
                }
                var t = (float)(age / flight.Duration);
                var progress = t * (2 - t);
                transform.Position = math.lerp(flight.Origin, flight.Destination, progress);
                transform.Position.y += 2 * t * (1 - progress);
                transform.Rotation = math.mul(flight.Rotation, quaternion.RotateZ(math.PI2 * progress));
            }
        }
    }
}
