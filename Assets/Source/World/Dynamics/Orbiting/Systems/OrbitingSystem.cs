using Unity.Burst;
using Unity.Entities;
using Unity.Transforms;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    [UpdateInGroup(typeof(TransformSystemGroup), OrderFirst = true)]
    public partial struct OrbitingSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Orbiter>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // schedule orbiters
            var orbitingJob = new OrbitingJob()
            {
                deltaTime = SystemAPI.Time.DeltaTime * GameDynamics.TimeMultiplier.Data,
            };
            orbitingJob.ScheduleParallel();
        }

        [BurstCompile]
        public partial struct OrbitingJob : IJobEntity
        {
            public float deltaTime;

            public void Execute(ref Orbiter orbiter, in OrbiterPoint point, ref LocalTransform transform)
            {
                var body = point.Body;
                transform.Position = orbiter.UpdateAngle(body.GravityCenter, body.Mass, deltaTime);
            }
        }
    }
}
