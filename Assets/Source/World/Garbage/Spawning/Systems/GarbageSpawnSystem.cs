using SpaceJunkyard.Assets.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using Random = UnityEngine.Random;

namespace SpaceJunkyard.World.Garbage.Spawning
{
    [UpdateAfter(typeof(TransformSystemGroup))]
    public partial struct GarbageSpawnSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameAssetReference>();
            state.RequireForUpdate<GarbagePatch>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var prefab = SystemAPI.GetSingleton<GameAssetReference>().GarbagePrefab;
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var now = SystemAPI.Time.ElapsedTime;

            foreach (var (patch, timer, instances, entity) in SystemAPI
                         .Query<RefRO<GarbagePatch>, RefRW<GarbageSpawnControl>, DynamicBuffer<GarbageInstanceEntry>>()
                         .WithEntityAccess())
            {
                if (!patch.ValueRO.IsActive)
                {
                    continue;
                }

                var config = patch.ValueRO.SpawnConfiguration;
                var remaining = config.SpawnLimit - instances.Length;
                if (remaining <= 0)
                {
                    continue;
                }

                // Each patch keeps its own cadence for its lifetime.
                ref var control = ref timer.ValueRW;
                if (control.NextSpawnTime == 0)
                {
                    control.Interval = Random.Range(config.SpawnRate.x, config.SpawnRate.y);
                    control.NextSpawnTime = now + control.Interval;
                }

                if (now < control.NextSpawnTime)
                {
                    continue;
                }

                control.NextSpawnTime = now + control.Interval;
                var count = math.min(config.SpawnCount, remaining);
                for (var i = 0; i < count; i++)
                {
                    var offset = Random.insideUnitCircle * (patch.ValueRO.PatchSize / 2f);
                    var spawn = commands.Instantiate(prefab);
                    commands.SetComponent(spawn, LocalTransform.FromPosition(new float3(offset.x, 0, offset.y)));
                    commands.AddComponent(spawn, new Parent { Value = entity });
                    commands.AppendToBuffer(entity, new GarbageInstanceEntry(spawn));
                }
            }

            commands.Playback(state.EntityManager);
        }
    }
}
