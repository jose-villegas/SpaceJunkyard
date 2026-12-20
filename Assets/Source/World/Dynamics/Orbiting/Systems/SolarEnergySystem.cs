using SpaceJunkyard.World.Astronomical;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    [UpdateBefore(typeof(OrbitingSystem))]
    [UpdateInGroup(typeof(TransformSystemGroup), OrderFirst = true)]
    public partial struct SolarEnergySystem : ISystem
    {
        private EntityQuery _casters;

        public void OnCreate(ref SystemState state)
        {
            _casters = SystemAPI.QueryBuilder().WithAll<ShadowCaster, Orbitable>().Build();
            state.RequireForUpdate<ShipEnergy>();
            state.RequireForUpdate<GameDynamics>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingletonEntity<Sunlight>(out var sun);
            var casters = _casters.ToEntityListAsync(state.WorldUpdateAllocator, state.Dependency, out var gathered);
            state.Dependency = new ChargeJob
            {
                Seconds = SystemAPI.GetSingleton<GameDynamics>().DeltaTime,
                Sun = sun,
                Range = sun == Entity.Null ? 0 : SystemAPI.GetComponent<Sunlight>(sun).Range,
                Casters = casters,
                Shadows = SystemAPI.GetComponentLookup<ShadowCaster>(true),
                Bodies = SystemAPI.GetComponentLookup<Orbitable>(true),
                Orbits = SystemAPI.GetComponentLookup<Orbiter>(true),
                Points = SystemAPI.GetComponentLookup<OrbiterPoint>(true),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true)
            }.ScheduleParallel(gathered);
        }

        [BurstCompile]
        [WithAll(typeof(LocalTransform))]
        private partial struct ChargeJob : IJobEntity
        {
            public double Seconds;
            public Entity Sun;
            public float Range;
            [ReadOnly] public NativeList<Entity> Casters;
            [ReadOnly] public ComponentLookup<ShadowCaster> Shadows;
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;
            [ReadOnly] public ComponentLookup<Orbiter> Orbits;
            [ReadOnly] public ComponentLookup<OrbiterPoint> Points;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;

            public void Execute(ref ShipEnergy energy, ref OrbitTransfer flight, in Orbiter ship, in OrbiterPoint point)
            {
                if (!point.TryResolve(Bodies, out var body))
                {
                    return;
                }

                var path = new Path { Parent = point.Body, Mass = body.Mass, Orbit = ship, Flight = flight };
                energy.Sunlit = Illuminated(path, 0);
                var start = 0.0;
                if (flight.Coasting && flight.UntilBurn <= Seconds)
                {
                    start = flight.UntilBurn;
                    Integrate(ref energy, path, 0, start);
                    // A missed launch window must be replanned. Once ignited, both burns are committed.
                    if (!energy.Powered)
                    {
                        flight = default;
                        path.Flight = default;
                    }
                }
                Integrate(ref energy, path, start, Seconds);
            }

            private void Integrate(ref ShipEnergy energy, in Path path, double start, double end)
            {
                // Bound the sampling interval in simulation time, then refine eclipse boundaries.
                while (start < end)
                {
                    var next = math.min(start + 1, end);
                    var light = Illuminated(path, next);
                    if (light != energy.Sunlit)
                    {
                        var crossing = Boundary(path, start, next, light);
                        energy.Advance(crossing - start);
                        energy.Sunlit = light;
                        start = crossing;
                    }
                    energy.Advance(next - start);
                    start = next;
                }
            }

            private double Boundary(in Path path, double low, double high, bool finalLight)
            {
                for (var i = 0; i < 12; i++)
                {
                    var mid = (low + high) * 0.5;
                    if (Illuminated(path, mid) == finalLight)
                    {
                        high = mid;
                    }
                    else
                    {
                        low = mid;
                    }
                }
                return (low + high) * 0.5;
            }

            private bool Illuminated(in Path path, double seconds)
            {
                if (Range <= 0 || !Bodies.TryGetComponent(Sun, out var source) || !source.Available)
                {
                    return false;
                }
                var position = path.Position(Center(path.Parent, seconds), seconds);
                var ray = Center(Sun, seconds) - position;
                var distance = math.lengthsq(ray);
                if (distance <= 0 || distance > Range * Range)
                {
                    return distance == 0;
                }
                foreach (var caster in Casters)
                {
                    if (Bodies[caster].Available &&
                        Shadows[caster].Blocks(Center(caster, seconds) - position, ray, distance))
                    {
                        return false;
                    }
                }
                return true;
            }

            private float3 Center(Entity entity, double seconds)
            {
                // Snapshot validation guarantees a bounded chain ending at a stationary root.
                var center = float3.zero;
                for (var depth = Bodies[entity].Depth; depth > 0; depth--)
                {
                    var orbit = Orbits[entity];
                    entity = Points[entity].Body;
                    center = orbit.UpdateAngle(center, Bodies[entity].Mass, seconds);
                }
                return center + Transforms[entity].Position;
            }
        }

        private struct Path
        {
            public Entity Parent;
            public double Mass;
            public Orbiter Orbit;
            public OrbitTransfer Flight;

            internal readonly float3 Position(float3 center, double seconds)
            {
                var orbit = Orbit;
                if (Flight.Remaining <= 0)
                {
                    return orbit.UpdateAngle(center, Mass, seconds);
                }
                var flight = Flight;
                flight.Advance(ref orbit, Mass, seconds);
                return orbit.CalculateCurrentEllipticalPosition(center);
            }
        }
    }
}
