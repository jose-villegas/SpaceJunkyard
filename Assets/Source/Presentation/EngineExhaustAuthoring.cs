using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    public sealed class EngineExhaustAuthoring : MonoBehaviour
    {
        [SerializeField] private Transform _plumes;
        [SerializeField] private float _nozzleX = 2.2f;
        [SerializeField, Min(0.1f)] private float _seconds = 1.6f;

        private sealed class Baker : Baker<EngineExhaustAuthoring>
        {
            public override void Bake(EngineExhaustAuthoring authoring)
            {
                if (authoring._plumes == null)
                {
                    return;
                }
                var ship = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(ship, new EngineExhaust { Duration = authoring._seconds });
                AddBuffer<ExhaustPlume>(ship).Add(new ExhaustPlume
                {
                    Flame = GetEntity(authoring._plumes, TransformUsageFlags.Dynamic | TransformUsageFlags.NonUniformScale),
                    NozzleX = authoring._nozzleX
                });
            }
        }
    }

    internal struct EngineExhaust : IComponentData
    {
        public float Duration;
        public float Remaining;
        public bool Retrograde;

        // A loaded ship may be in the middle of a burn, whose ignition nobody saw.
        internal void Relight(OrbitTransfer flight)
        {
            Remaining = flight.Burning ? Duration : 0;
            Retrograde = flight.Impulse < 0;
        }
    }

    // Flames that stretch from one nozzle position along their own X axis.
    [InternalBufferCapacity(2)]
    internal struct ExhaustPlume : IBufferElementData
    {
        public Entity Flame;
        public float NozzleX;
    }

    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(OrbitingSystem))]
    [UpdateBefore(typeof(CollectionSystem))]
    [UpdateBefore(typeof(LocalToWorldSystem))]
    internal partial struct EngineExhaustSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<EngineExhaust>();
            state.RequireForUpdate<GameDynamics>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Each ship writes its child transform through a lookup, so schedule a single writer.
            new ExhaustJob
            {
                // Flames go out in real time, but stand still with the world.
                Seconds = SystemAPI.GetSingleton<GameDynamics>().Paused ? 0 : SystemAPI.Time.DeltaTime,
                Batteries = SystemAPI.GetComponentLookup<ShipEnergy>(true),
                Matrices = SystemAPI.GetComponentLookup<PostTransformMatrix>()
            }.Schedule();
        }

        [BurstCompile]
        private partial struct ExhaustJob : IJobEntity
        {
            public float Seconds;
            [ReadOnly] public ComponentLookup<ShipEnergy> Batteries;
            public ComponentLookup<PostTransformMatrix> Matrices;

            public void Execute(Entity entity, ref EngineExhaust engine, ref LocalTransform ship,
                in OrbitTransfer flight, in DynamicBuffer<ExhaustPlume> plumes)
            {
                engine.Remaining = math.max(0, engine.Remaining - Seconds);
                if (flight.BurnDeltaV != 0)
                {
                    engine.Remaining = engine.Duration;
                    engine.Retrograde = flight.BurnDeltaV < 0;
                }
                // Fast-forward can outlast the burn while the real-time plume is still visible.
                if (!flight.Burning && engine.Remaining > 0 && Batteries.TryGetComponent(entity, out var battery) &&
                    (battery.OpenSeconds > 0 || battery.Interval.StowOnArrival))
                {
                    engine.Remaining = 0;
                }
                var firing = flight.Burning || engine.Remaining > 0;
                if (firing && engine.Retrograde)
                {
                    ship.Rotation = quaternion.RotateY((float)flight.Heading + math.PI);
                }

                // Stretch the authored clay flames about the nozzles, keeping their spacing.
                var power = flight.Burning ? 1 : math.saturate(3 * engine.Remaining / engine.Duration);
                var length = math.max(0.001f, power * 5);
                var matrix = float4x4.Scale(length, math.max(0.001f, power * 1.5f), 1);
                foreach (var plume in plumes)
                {
                    if (Matrices.HasComponent(plume.Flame))
                    {
                        matrix.c3.x = plume.NozzleX * (1 - length);
                        Matrices[plume.Flame] = new PostTransformMatrix { Value = matrix };
                    }
                }
            }
        }
    }
}
