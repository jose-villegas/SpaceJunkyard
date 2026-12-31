using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Models
{
    public sealed class SolarLeafAuthoring : MonoBehaviour
    {
        [SerializeField, Min(0)] private int _index;
        [SerializeField, Min(0.01f)] private float _pitch = SolarLeaf.DefaultPitch;

        private SolarLeaf Leaf()
        {
            return new SolarLeaf { Index = _index, Pitch = _pitch };
        }

        private sealed class Baker : Baker<SolarLeafAuthoring>
        {
            public override void Bake(SolarLeafAuthoring authoring)
            {
                var ship = GetComponentInParent<CollectorAuthoring>();
                // Retain the wing's local hinge frame when baking the hierarchy.
                var mount = GetComponent<Transform>(GetParent());
                GetEntity(mount, TransformUsageFlags.Dynamic);
                var leaf = authoring.Leaf();
                // A loose wings prefab gets its ship when the player's design is assembled.
                leaf.Ship = ship == null ? Entity.Null : GetEntity(ship, TransformUsageFlags.Dynamic);
                var frame = ship == null ? GetComponent<Transform>(GetParent(mount)) : GetComponent<Transform>(ship);
                leaf.Mount = Quaternion.Inverse(frame.rotation) * mount.rotation;
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), leaf);
            }
        }
    }

    public struct SolarLeaf : IComponentData
    {
        // Pleats on each side of the ship.
        internal const int Count = 4;
        internal const float DefaultPitch = 0.84f;
        // Half size of the pleat mesh.
        internal static readonly float3 Size = new(0.78f, 0.08f, 0.42f);

        public Entity Ship;
        public int Index;
        public float Pitch;
        internal quaternion Mount;
        // Where the open stack is turned to about its arm. All leaves of a stack work out the same. NaN on new wings, which
        // take their side at once, even on a ship that has its wings open.
        internal float Roll;

        // How far each pleat stands up from the open panel.
        internal static float FoldAngle(float deployment)
        {
            return math.radians(77f) * (1 - math.smoothstep(0, 0.75f, deployment));
        }

        internal readonly LocalTransform Pose(float deployment, float roll)
        {
            // Alternating mountain and valley folds keep adjacent edges on a common hinge.
            var angle = FoldAngle(deployment);
            math.sincos(angle, out var rise, out var run);
            var center = Pitch * new float3(0, 0.5f * rise, (Index + 0.5f) * run);
            var hinge = quaternion.RotateX((Index & 1) == 0 ? -angle : angle);
            var turn = quaternion.RotateZ(roll * SolarAim.RollShare(deployment));
            return LocalTransform.FromPositionRotation(math.rotate(turn, center), math.mul(turn, hinge));
        }
    }

    internal sealed class SolarAimBaker : Baker<CollectorAuthoring>
    {
        public override void Bake(CollectorAuthoring authoring)
        {
            AddComponent<SolarAim>(GetEntity(TransformUsageFlags.Dynamic));
        }
    }

    internal struct SolarAim : IComponentData
    {
        // Panels start rolling to the light once the stack is this far open.
        internal const float RollStart = 0.35f;
        // Half a turn takes ten seconds.
        internal const float RollSpeed = math.PI / 10;
        // Along the arm the light tells no side from the other. This close to it, as a sine, the panels rest.
        private const float Rest = 0.14f;

        internal float Deployment;
        // As it was a step before.
        internal float Before;
        // Direction in the ship's frame. Each mount turns its own panels towards it.
        internal float3 Light;

        internal static float RollShare(float deployment)
        {
            return math.smoothstep(RollStart, 1, deployment);
        }

        // Folded panels choose their side at once. While they open or close they keep it, so they never turn round halfway.
        internal readonly float Follow(float roll, float3 light, float3 up, float seconds)
        {
            if (math.length(light.xy) < Rest)
            {
                return math.isnan(roll) ? 0 : roll;
            }
            // Only the blue faces count, which look up at first.
            var target = math.atan2(-light.x, light.y);
            if (math.isnan(roll) || Before <= RollStart || Deployment <= RollStart)
            {
                return target;
            }
            return Before < 1 || Deployment < 1 ? roll : Turn(roll, target, up, RollSpeed * seconds);
        }

        // The shorter way round. Where both are about as long, the blue faces go over the top.
        private static float Turn(float roll, float target, float3 up, float most)
        {
            var way = Wrap(target - roll);
            // How fast the blue faces rise when the roll grows. Near the top it hardly matters, and the shorter way wins again.
            // That fades slower than the panels roll, so they never change their mind on the way.
            var over = -math.cos(roll) * up.x - math.sin(roll) * up.y;
            if (math.PI - math.abs(way) < math.radians(10) * math.abs(over) && over * way < 0)
            {
                way -= math.sign(way) * 2 * math.PI;
            }
            return Wrap(roll + math.clamp(way, -most, most));
        }

        private static float Wrap(float angle)
        {
            return angle - 2 * math.PI * math.round(angle / (2 * math.PI));
        }
    }

    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(CollectionSystem))]
    [UpdateAfter(typeof(EngineExhaustSystem))]
    [UpdateBefore(typeof(CargoPaymentSystem))]
    [UpdateBefore(typeof(LocalToWorldSystem))]
    internal partial struct SolarLeafSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SolarLeaf>();
            state.RequireForUpdate<GameDynamics>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingletonEntity<Sunlight>(out var sun);
            new AimJob
            {
                Sun = sun,
                Bodies = SystemAPI.GetComponentLookup<Orbitable>(true)
            }.ScheduleParallel();
            new FoldJob
            {
                Aims = SystemAPI.GetComponentLookup<SolarAim>(true),
                Delta = (float)SystemAPI.GetSingleton<GameDynamics>().DeltaTime
            }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct AimJob : IJobEntity
        {
            public Entity Sun;
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;

            public void Execute(ref SolarAim aim, in ShipEnergy energy, in LocalTransform ship)
            {
                var light = Bodies.TryGetComponent(Sun, out var source) && source.Available
                    ? ship.InverseTransformDirection(source.Center - ship.Position)
                    : math.up();
                aim.Before = aim.Deployment;
                aim.Deployment = energy.Deployment;
                aim.Light = math.normalizesafe(light, math.up());
            }
        }

        [BurstCompile]
        private partial struct FoldJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<SolarAim> Aims;
            public float Delta;

            public void Execute(ref LocalTransform transform, ref SolarLeaf leaf)
            {
                if (Aims.TryGetComponent(leaf.Ship, out var aim))
                {
                    var frame = math.conjugate(leaf.Mount);
                    leaf.Roll = aim.Follow(leaf.Roll, math.rotate(frame, aim.Light), math.rotate(frame, math.up()), Delta);
                    transform = leaf.Pose(aim.Deployment, leaf.Roll);
                }
            }
        }
    }
}
