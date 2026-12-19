using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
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
            var delta = SystemAPI.GetSingleton<GameDynamics>().DeltaTime;
            var bodies = SystemAPI.GetComponentLookup<Orbitable>(true);
            new TransferJob { DeltaTime = delta, Bodies = bodies }.ScheduleParallel();
            new OrbitingJob { DeltaTime = delta, Bodies = bodies }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct TransferJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;
            public double DeltaTime;

            public void Execute(ref OrbitTransfer flight, ref Orbiter orbit, in OrbiterPoint point,
                ref LocalTransform transform)
            {
                if (!point.TryResolve(Bodies, out var body))
                {
                    return;
                }
                flight.Advance(ref orbit, body.Mass, DeltaTime);
                transform.Position = orbit.CalculateCurrentEllipticalPosition(body.Center);
                transform.Rotation = quaternion.RotateY((float)flight.Heading);
            }
        }

        [BurstCompile]
        [WithNone(typeof(OrbitTransfer))]
        private partial struct OrbitingJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;
            public double DeltaTime;

            public void Execute(ref Orbiter orbiter, in OrbiterPoint point, ref LocalTransform transform)
            {
                if (!point.TryResolve(Bodies, out var body))
                {
                    return;
                }
                transform.Position = orbiter.UpdateAngle(body.Center, body.Mass, DeltaTime);
                if (orbiter.AlignToOrbit)
                {
                    transform.Rotation = quaternion.RotateY((float)orbiter.CurrentAngle);
                }
            }
        }
    }
}
