using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Garbage;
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
                Orders = SystemAPI.GetComponentLookup<Collector>(true),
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
            [ReadOnly] public ComponentLookup<Collector> Orders;
            [ReadOnly] public ComponentLookup<ShadowCaster> Shadows;
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;
            [ReadOnly] public ComponentLookup<Orbiter> Orbits;
            [ReadOnly] public ComponentLookup<OrbiterPoint> Points;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;

            public void Execute(Entity entity, ref ShipEnergy energy, ref OrbitTransfer flight, in Orbiter ship,
                in OrbiterPoint point)
            {
                // A suspended orbit has no work time, even if the previous tick was fully powered.
                // Before it sets off, a ship with an order keeps its panels open, to charge for the trip.
                energy.Interval = new PowerInterval(energy.Powered)
                {
                    StowOnArrival = Orders.TryGetComponent(entity, out var order) && order.Target != Entity.Null &&
                        order.Phase != CollectionPhase.Searching
                };
                if (!point.TryResolve(Bodies, out var body))
                {
                    return;
                }

                var path = new Path { Parent = point.Body, Mass = body.Mass, Orbit = ship, Flight = flight };
                path.MaxSpeed = RelativeSpeedBound(path);
                var clearance = Clearance(path, 0);
                energy.Sunlit = clearance >= 0;
                var start = 0.0;
                var ignition = flight.BurnWindows().x;
                if (flight.AwaitsIgnition && ignition <= Seconds)
                {
                    start = math.max(0, ignition);
                    clearance = Integrate(ref energy, path, 0, start, clearance);
                    // A missed launch window must be replanned. Once ignited, both burns are committed and paid for.
                    // Rounding, or a tick while the clock stands still, can bring the ignition up again in the next one.
                    if (energy.Kept == 0 && !energy.TryDepart())
                    {
                        flight = flight.MissIgnition(start);
                        path.Flight = default;
                        energy.Interval.MissedLaunch = true;
                        energy.Interval.StowOnArrival = false;
                    }
                }
                Integrate(ref energy, path, start, Seconds, clearance);
            }

            private double RelativeSpeedBound(in Path path)
            {
                var fastest = 0.0;
                foreach (var caster in Casters)
                {
                    if (Bodies[caster].Available)
                    {
                        fastest = math.max(fastest, CenterSpeed(caster));
                    }
                }
                var sun = Bodies.TryGetComponent(Sun, out var source) && source.Available ? CenterSpeed(Sun) : 0;
                // Allow for periapsis and the powered arcs during a transfer.
                var speed = path.Orbit.CircularSpeed(path.Mass);
                if (path.Flight.Remaining > 0)
                {
                    speed = 2 * math.max(speed, path.Flight.Arrival.CircularSpeed(path.Mass));
                }
                return speed + CenterSpeed(path.Parent) + sun + fastest;
            }

            private double CenterSpeed(Entity entity)
            {
                var speed = 0.0;
                for (var depth = Bodies[entity].Depth; depth > 0; depth--)
                {
                    var orbit = Orbits[entity];
                    entity = Points[entity].Body;
                    speed += orbit.CircularSpeed(Bodies[entity].Mass);
                }
                return speed;
            }

            private double Integrate(ref ShipEnergy energy, in Path path, double start, double end, double clearance)
            {
                var burns = path.Flight.BurnWindows();
                while (start < end)
                {
                    // A small moon can cross the entire ray between two sunlit samples.
                    // Shorten the step near any boundary, down to 1/128 simulation second.
                    var step = math.clamp(math.abs(clearance) / path.MaxSpeed, 1.0 / 128, 1);
                    var next = math.min(start + step, end);
                    clearance = Clearance(path, next);
                    var light = clearance >= 0;
                    if (light != energy.Sunlit)
                    {
                        var crossing = Boundary(path, start, next, light);
                        energy.Advance(start, crossing, burns);
                        energy.Sunlit = light;
                        start = crossing;
                    }
                    energy.Advance(start, next, burns);
                    start = next;
                }
                return clearance;
            }

            private double Boundary(in Path path, double low, double high, bool finalLight)
            {
                for (var i = 0; i < 12; i++)
                {
                    var mid = (low + high) * 0.5;
                    if ((Clearance(path, mid) >= 0) == finalLight)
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

            private double Clearance(in Path path, double seconds)
            {
                if (Range <= 0 || !Bodies.TryGetComponent(Sun, out var source) || !source.Available)
                {
                    return double.NegativeInfinity;
                }
                var position = path.Position(Center(path.Parent, seconds), seconds);
                var ray = Center(Sun, seconds) - position;
                var distance = math.lengthsq(ray);
                if (distance <= 0)
                {
                    return Range;
                }
                var clearance = Range - math.sqrt(distance);
                foreach (var caster in Casters)
                {
                    if (Bodies[caster].Available)
                    {
                        var offset = Center(caster, seconds) - position;
                        var separation = ShadowCaster.SeparationSquared(offset, ray, distance);
                        clearance = math.min(clearance, math.sqrt(separation) - Shadows[caster].Radius);
                    }
                }
                return clearance;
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
            public double MaxSpeed;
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
