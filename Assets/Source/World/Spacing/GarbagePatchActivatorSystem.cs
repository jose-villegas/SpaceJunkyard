using SpaceJunkyard.World.Garbage.Spawning;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Spacing
{
    [UpdateAfter(typeof(OrbitalPatchInstancingSystem))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct GarbagePatchActivatorSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RequestGarbagePatchActivatorCheck>();
            state.RequireForUpdate<StationPrefab>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var stations = SystemAPI.GetSingletonBuffer<StationPrefab>(true);
            if (stations.IsEmpty)
            {
                return;
            }
            var patches = SystemAPI.GetComponentLookup<GarbagePatch>();
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (areas, body) in SystemAPI.Query<DynamicBuffer<OrbitalAreaBufferEntry>>()
                         .WithAll<RequestGarbagePatchActivatorCheck>().WithEntityAccess())
            {
                // Instancing appends each ring in patch order. A new ring restarts at index zero.
                var start = 0;
                while (start < areas.Length)
                {
                    if (!patches.TryGetComponent(areas[start].Entity, out var first) || first.IsOccupied)
                    {
                        start++;
                        continue;
                    }

                    var end = start + 1;
                    while (end < areas.Length && patches.TryGetComponent(areas[end].Entity, out var next)
                           && !next.IsOccupied && next.PatchIndex == first.PatchIndex + end - start)
                    {
                        end++;
                    }

                    Activate(areas, patches, start, end, first.PatchedOrbitConfiguration, stations, commands);
                    start = end;
                }
                commands.RemoveComponent<RequestGarbagePatchActivatorCheck>(body);
            }
            commands.Playback(state.EntityManager);
        }

        private static void Activate(DynamicBuffer<OrbitalAreaBufferEntry> areas,
            ComponentLookup<GarbagePatch> patches, int start, int end, PatchedOrbitAreaConfigurationEntry ring,
            DynamicBuffer<StationPrefab> stations, EntityCommandBuffer commands)
        {
            var width = ring.PerPatchOccupation;
            if (width <= 0 || end - start < width)
            {
                return;
            }

            var count = math.clamp(ring.StationCount, 1, (end - start) / width);
            for (var i = 0; i < count; i++)
            {
                var slot = start + i * (end - start) / count;
                var anchor = areas[slot].Entity;
                var station = commands.Instantiate(stations[i % stations.Length].Value);
                commands.AddComponent(station, new Parent { Value = anchor });
                commands.AddComponent(anchor, new GarbageSpawnControl
                {
                    Station = station,
                    Random = Random.CreateFromIndex((uint)slot)
                });
                for (var j = 0; j < width; j++)
                {
                    ref var patch = ref patches.GetRefRW(areas[slot + j].Entity).ValueRW;
                    patch.IsActive = j == 0;
                    patch.IsOccupied = true;
                }
            }
        }
    }
}
