using SpaceJunkyard.World.Astronomical;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct OrbiterPointUpdateSystem : ISystem
    {
        private EntityQuery _orbitablesQuery;
        
        public void OnCreate(ref SystemState state)
        {
            // state update
            state.RequireForUpdate<Orbiter>();
            _orbitablesQuery = SystemAPI.QueryBuilder().WithAll<AstronomicalBody, Orbitable, LocalTransform>().Build();
            state.RequireForUpdate(_orbitablesQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var bodies = CollectionHelper.CreateNativeArray<AstronomicalBody>(
                _orbitablesQuery.CalculateEntityCount(), state.WorldUpdateAllocator);

            // schedule orbiter point update
            var gravityCenterUpdate = new GravityCenterUpdateJob()
            {
                orbitableBodies = bodies,
            };
            gravityCenterUpdate.ScheduleParallel();
            
            // schedule orbiter point update
            var orbiterReferenceUpdate = new OrbiterPointReferenceUpdateJob()
            {
                orbitableBodies = bodies
            };
            orbiterReferenceUpdate.ScheduleParallel();
        }
        
        [BurstCompile]
        public partial struct GravityCenterUpdateJob : IJobEntity
        {
            public NativeArray<AstronomicalBody> orbitableBodies;

            public void Execute([EntityIndexInQuery] int index, ref AstronomicalBody astronomicalBody,
                in LocalTransform localTransform, in Orbitable _)
            {
                // update center position
                astronomicalBody.GravityCenter = localTransform.Position;
                // save copy for value updates
                orbitableBodies[index] = astronomicalBody;
            }
        }

        [BurstCompile]
        public partial struct OrbiterPointReferenceUpdateJob : IJobEntity
        {
            [ReadOnly] public NativeArray<AstronomicalBody> orbitableBodies;

            public void Execute(ref OrbiterPoint orbiterPoint)
            {
                var bodyName = orbiterPoint.Body.Name;

                // check if position from within orbitable positions
                foreach (var orbitable in orbitableBodies)
                {
                    if (orbitable.Name == bodyName)
                    {
                        orbiterPoint.ModifyCenter(orbitable.GravityCenter);
                    }
                }
            }
        }
    }
}
