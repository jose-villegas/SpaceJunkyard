using Unity.Collections;
using Unity.Entities;
using Random = UnityEngine.Random;

namespace SpaceJunkyard.World.Spacing
{
    [UpdateAfter(typeof(OrbitalPatchInstancingSystem))]
    public partial struct GarbagePatchActivatorSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RequestGarbagePatchActivatorCheck>();
        }

        public void OnUpdate(ref SystemState state)
        {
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

                    Activate(areas, patches, start, end, first.PatchedOrbitConfiguration.PerPatchOccupation);
                    start = end;
                }
                commands.RemoveComponent<RequestGarbagePatchActivatorCheck>(body);
            }
            commands.Playback(state.EntityManager);
        }

        private static void Activate(DynamicBuffer<OrbitalAreaBufferEntry> areas,
            ComponentLookup<GarbagePatch> patches, int start, int end, int width)
        {
            if (width <= 0 || end - start < width)
            {
                return;
            }

            var count = Random.Range(1, (end - start) / width + 1);
            var spare = end - start - count * width;
            for (var i = 0; i < count; i++)
            {
                var gap = Random.Range(0, spare + 1);
                start += gap;
                spare -= gap;
                for (var j = 0; j < width; j++)
                {
                    ref var patch = ref patches.GetRefRW(areas[start++].Entity).ValueRW;
                    patch.IsActive = j == 0;
                    patch.IsOccupied = true;
                }
            }
        }
    }
}
