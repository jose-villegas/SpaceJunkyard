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
                if (!patch.ValueRO.IsActive || !SystemAPI.Exists(timer.ValueRO.Station))
                {
                    continue;
                }

                ref var control = ref timer.ValueRW;
                if (now < control.NextSpawnTime)
                {
                    continue;
                }

                var remaining = patch.ValueRO.SpawnConfiguration.SpawnLimit - instances.Length;
                if (remaining > 0)
                {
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

            public void EmitDue(ref GarbageSpawnControl control, in GarbagePatch patch, double now, int remaining)
            {
                var config = patch.SpawnConfiguration;
                var center = patch.PocketCenter;
                var spread = patch.PatchSize * 0.9f;
                if (control.NextSpawnTime == 0)
                {
                    control.Interval = math.max(0.01f, control.Random.NextFloat(config.SpawnRate.x, config.SpawnRate.y));
                    control.NextSpawnTime = now + control.Interval;
                    Emit(ref control, center, spread, math.min(config.InitialCount, remaining));
                    return;
                }

                // Consume each batch's random draws in the same order at every simulation speed.
                var range = config.SpawnCountValues;
                while (remaining > 0 && control.NextSpawnTime <= now)
                {
                    var count = math.min(remaining, control.Random.NextInt(range.x, math.max(range.x, range.y)));
                    Emit(ref control, center, spread, count);
                    remaining -= count;
                    control.NextSpawnTime += control.Interval;
                }
            }

            private void Emit(ref GarbageSpawnControl control, float3 center, float spread, int count)
            {
                for (var i = 0; i < count; i++)
                {
                    var offset = control.Random.NextFloat2Direction() * math.sqrt(control.Random.NextFloat());
                    var position = center + new float3(offset.x, 0, offset.y) * spread;
                    var rotation = control.Random.NextQuaternionRotation();
                    var scale = Scale * control.Random.NextFloat(0.7f, 1.25f);
                    var spawn = Commands.Instantiate(Prefab);
                    Commands.SetComponent(spawn, LocalTransform.FromPositionRotationScale(position, rotation, scale));
                    Commands.AddComponent(spawn, new Parent { Value = Anchor });
                    Commands.AppendToBuffer(Anchor, new GarbageInstanceEntry(spawn));
                }
            }
        }
    }
}
