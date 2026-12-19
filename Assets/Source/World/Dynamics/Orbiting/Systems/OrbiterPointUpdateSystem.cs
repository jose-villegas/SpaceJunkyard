using SpaceJunkyard.World.Astronomical;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    [RequireMatchingQueriesForUpdate]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct OrbiterPointUpdateSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new SnapshotJob
            {
                Bodies = SystemAPI.GetComponentLookup<AstronomicalBody>(true),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                DisabledBodies = SystemAPI.GetComponentLookup<Disabled>(true)
            }.ScheduleParallel();
        }

        [BurstCompile]
        [WithOptions(EntityQueryOptions.IncludeDisabledEntities)]
        private partial struct SnapshotJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<AstronomicalBody> Bodies;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            [ReadOnly] public ComponentLookup<Disabled> DisabledBodies;

            public void Execute(Entity entity, ref Orbitable snapshot)
            {
                // Lookups can still find disabled entities. Clear their last usable snapshot.
                snapshot = default;
                if (!DisabledBodies.HasComponent(entity) && Bodies.TryGetComponent(entity, out var body) &&
                    Transforms.TryGetComponent(entity, out var transform))
                {
                    snapshot.Mass = body.Mass;
                    snapshot.Center = transform.Position;
                }
            }
        }
    }
}
