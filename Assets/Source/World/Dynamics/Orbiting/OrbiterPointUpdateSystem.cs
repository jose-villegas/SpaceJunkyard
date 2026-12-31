using SpaceJunkyard.World.Astronomical;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct OrbiterPointUpdateSystem : ISystem
    {
        private EntityQuery _bodies;

        public void OnCreate(ref SystemState state)
        {
            _bodies = SystemAPI.QueryBuilder().WithAllRW<Orbitable>()
                .WithOptions(EntityQueryOptions.IncludeDisabledEntities).Build();
            state.RequireForUpdate(_bodies);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Only the bodies traverse their ancestors. Use one writer because this job also
            // checks membership through the snapshot lookup, without reading previous values.
            new SnapshotJob
            {
                BodyCount = _bodies.CalculateEntityCountWithoutFiltering(),
                Snapshots = SystemAPI.GetComponentLookup<Orbitable>(),
                Bodies = SystemAPI.GetComponentLookup<AstronomicalBody>(true),
                Points = SystemAPI.GetComponentLookup<OrbiterPoint>(true),
                Orbits = SystemAPI.GetComponentLookup<Orbiter>(true),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                DisabledBodies = SystemAPI.GetComponentLookup<Disabled>(true),
                Prefabs = SystemAPI.GetComponentLookup<Prefab>(true)
            }.Schedule(_bodies);
        }

        [BurstCompile]
        private partial struct SnapshotJob : IJobEntity
        {
            public int BodyCount;
            public ComponentLookup<Orbitable> Snapshots;
            [ReadOnly] public ComponentLookup<AstronomicalBody> Bodies;
            [ReadOnly] public ComponentLookup<OrbiterPoint> Points;
            [ReadOnly] public ComponentLookup<Orbiter> Orbits;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            [ReadOnly] public ComponentLookup<Disabled> DisabledBodies;
            [ReadOnly] public ComponentLookup<Prefab> Prefabs;

            public void Execute(Entity entity)
            {
                Snapshots[entity] = Resolve(entity);
            }

            private Orbitable Resolve(Entity entity)
            {
                var snapshot = new Orbitable();
                // A valid path must reach a stationary root before any body repeats.
                for (var depth = 0; depth < BodyCount; depth++)
                {
                    if (!IsUsable(entity, out var body))
                    {
                        return default;
                    }
                    if (depth == 0)
                    {
                        snapshot.Mass = body.Mass;
                    }
                    if (!Points.TryGetComponent(entity, out var point))
                    {
                        snapshot.Depth = depth;
                        return Orbits.HasComponent(entity) ? default : snapshot;
                    }
                    if (!Orbits.HasComponent(entity))
                    {
                        return default;
                    }
                    entity = point.Body;
                }
                return default;
            }

            private bool IsUsable(Entity entity, out AstronomicalBody body)
            {
                return Bodies.TryGetComponent(entity, out body) && body.Mass > 0 && math.isfinite(body.Mass) &&
                    Snapshots.HasComponent(entity) && Transforms.HasComponent(entity) &&
                    !DisabledBodies.HasComponent(entity) && !Prefabs.HasComponent(entity);
            }
        }
    }
}
