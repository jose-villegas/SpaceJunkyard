using SpaceJunkyard.World.Garbage;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    [UpdateInGroup(typeof(TransformSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(LocalToWorldSystem))]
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
            // Read the powered intervals before Advance discards a completed flight.
            new FuelJob { DeltaTime = delta, Bodies = bodies }.ScheduleParallel();
            // Advance once in parent-relative coordinates. Resolve the whole chain before
            // publishing positions to the transform group, regardless of entity order.
            new TransferJob { DeltaTime = delta, Bodies = bodies }.ScheduleParallel();
            new OrbitingJob { DeltaTime = delta, Bodies = bodies }.ScheduleParallel();
            new CenterJob
            {
                Points = SystemAPI.GetComponentLookup<OrbiterPoint>(true),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true)
            }.ScheduleParallel();
            new PlacementJob { Bodies = bodies }.ScheduleParallel();
        }

        [BurstCompile]
        [WithAll(typeof(Orbiter), typeof(LocalTransform))]
        private partial struct FuelJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;
            public double DeltaTime;

            public void Execute(ref ShipFuel fuel, in ShipWeight weight, in ShipCargo cargo, in OrbitTransfer flight,
                in OrbiterPoint point)
            {
                if (point.TryResolve(Bodies, out _))
                {
                    var spent = weight.Spent(flight.DeltaVWithin(DeltaTime), cargo.Count, fuel.Remaining);
                    fuel.Remaining = math.max(0, fuel.Remaining - spent);
                }
            }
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
                transform.Position = orbit.CalculateCurrentEllipticalPosition(default);
                transform.Rotation = quaternion.RotateY((float)flight.Attitude);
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
                transform.Position = orbiter.UpdateAngle(default, body.Mass, DeltaTime);
                if (orbiter.AlignToOrbit)
                {
                    transform.Rotation = quaternion.RotateY((float)orbiter.CurrentAngle);
                }
            }
        }

        [BurstCompile]
        private partial struct CenterJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<OrbiterPoint> Points;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;

            public void Execute(Entity entity, ref Orbitable body)
            {
                if (!body.Available)
                {
                    return;
                }
                double3 center = Transforms[entity].Position;
                for (var i = 0; i < body.Depth; i++)
                {
                    entity = Points[entity].Body;
                    center += Transforms[entity].Position;
                }
                body.Center = (float3)center;
            }
        }

        [BurstCompile]
        [WithAll(typeof(Orbiter))]
        private partial struct PlacementJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;

            public void Execute(in OrbiterPoint point, ref LocalTransform transform)
            {
                if (point.TryResolve(Bodies, out var body))
                {
                    transform.Position += body.Center;
                }
            }
        }
    }
}
