using Unity.Burst;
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
            // Every ship and its moving destination must advance on the same clock.
            var scale = 1f;
            foreach (var flight in SystemAPI.Query<RefRO<OrbitTransfer>>())
            {
                if (flight.ValueRO.Remaining > 0)
                {
                    scale = math.max(scale, flight.ValueRO.TimeScale);
                }
            }
            var delta = (double)SystemAPI.Time.DeltaTime * GameDynamics.TimeMultiplier.Data * scale;
            new TransferJob { DeltaTime = delta }.ScheduleParallel();
            new OrbitingJob { DeltaTime = delta }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct TransferJob : IJobEntity
        {
            public double DeltaTime;

            public void Execute(ref OrbitTransfer flight, ref Orbiter orbit, in OrbiterPoint point,
                ref LocalTransform transform)
            {
                var body = point.Body;
                flight.Advance(ref orbit, body.Mass, DeltaTime);
                transform.Position = orbit.CalculateCurrentEllipticalPosition(body.GravityCenter);
                transform.Rotation = quaternion.RotateY((float)flight.Heading);
            }
        }

        [BurstCompile]
        [WithNone(typeof(OrbitTransfer))]
        public partial struct OrbitingJob : IJobEntity
        {
            public double DeltaTime;

            public void Execute(ref Orbiter orbiter, in OrbiterPoint point, ref LocalTransform transform)
            {
                var body = point.Body;
                transform.Position = orbiter.UpdateAngle(body.GravityCenter, body.Mass, DeltaTime);
                if (orbiter.AlignToOrbit)
                {
                    transform.Rotation = quaternion.RotateY((float)orbiter.CurrentAngle);
                }
            }
        }
    }
}
