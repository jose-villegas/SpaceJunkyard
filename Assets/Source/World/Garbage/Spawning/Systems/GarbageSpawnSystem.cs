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
            var scale = SystemAPI.GetComponent<LocalTransform>(prefab).Scale;
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var now = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;

            foreach (var (patch, timer, instances, entity) in SystemAPI
                         .Query<RefRO<GarbagePatch>, RefRW<GarbageSpawnControl>, DynamicBuffer<GarbageInstanceEntry>>()
                         .WithEntityAccess())
            {
                if (!patch.ValueRO.IsActive || !SystemAPI.Exists(timer.ValueRO.Station))
                {
                    continue;
                }

                var config = patch.ValueRO.SpawnConfiguration;
                var remaining = config.SpawnLimit - instances.Length;
                ref var control = ref timer.ValueRW;
                if (remaining <= 0)
                {
                    // A full pocket cannot bank missed spawns.
                    control.NextSpawnTime = math.max(control.NextSpawnTime, now);
                    continue;
                }

                if (now < control.NextSpawnTime)
                {
                    continue;
                }

                var count = DuePieces(ref control, config, now, remaining);
                var center = patch.ValueRO.PocketCenter;
                for (var i = 0; i < count; i++)
                {
                    var offset = control.Random.NextFloat2Direction() * math.sqrt(control.Random.NextFloat());
                    var position = center + new float3(offset.x, 0, offset.y) * patch.ValueRO.PatchSize * 0.9f;
                    var spawn = commands.Instantiate(prefab);
                    commands.SetComponent(spawn, LocalTransform.FromPositionRotationScale(position,
                        control.Random.NextQuaternionRotation(), scale * control.Random.NextFloat(0.7f, 1.25f)));
                    commands.AddComponent(spawn, new Parent { Value = entity });
                    commands.AppendToBuffer(entity, new GarbageInstanceEntry(spawn));
                }
            }

            // Make the new children available to the transform group in their first visible frame.
            if (!commands.IsEmpty)
            {
                commands.Playback(state.EntityManager);
            }
        }

        private static int DuePieces(ref GarbageSpawnControl control, GarbagePatchesSpawnerConfiguration config,
            double now, int remaining)
        {
            if (control.NextSpawnTime == 0)
            {
                control.Interval = math.max(0.01f, control.Random.NextFloat(config.SpawnRate.x, config.SpawnRate.y));
                control.NextSpawnTime = now + control.Interval;
                return math.min(config.InitialCount, remaining);
            }
            var range = config.SpawnCountValues;
            var count = 0;
            while (count < remaining && control.NextSpawnTime <= now)
            {
                control.NextSpawnTime += control.Interval;
                count += control.Random.NextInt(range.x, math.max(range.x, range.y));
            }
            return math.min(count, remaining);
        }
    }
}
