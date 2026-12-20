using SpaceJunkyard.World.Astronomical;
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
    public sealed class SolarLeafAuthoring : MonoBehaviour
    {
        [SerializeField, Min(0)] private int _index;
        [SerializeField, Min(0.01f)] private float _pitch = SolarLeaf.DefaultPitch;

        internal void Preview(float deployment)
        {
            var sun = RenderSettings.sun;
            var light = sun == null ? Vector3.up : transform.parent.InverseTransformDirection(-sun.transform.forward);
            var pose = Leaf().Pose(deployment, SolarAim.Tilt(light, deployment));
            transform.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
        }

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

        // How far each pleat stands up from the open panel.
        internal static float FoldAngle(float deployment)
        {
            return math.radians(77f) * (1 - math.smoothstep(0, 0.75f, deployment));
        }

        internal readonly LocalTransform Pose(float deployment, quaternion tilt)
        {
            // Alternating mountain and valley folds keep adjacent edges on a common hinge.
            var angle = FoldAngle(deployment);
            math.sincos(angle, out var rise, out var run);
            var center = Pitch * new float3(0, 0.5f * rise, (Index + 0.5f) * run);
            var hinge = quaternion.RotateX((Index & 1) == 0 ? -angle : angle);
            return LocalTransform.FromPositionRotation(math.rotate(tilt, center), math.mul(tilt, hinge));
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
        // Panels start turning to the light once the stack is this far open.
        internal const float TiltStart = 0.35f;

        internal float Deployment;
        // Direction in the ship's frame. Each mount turns its own panels towards it.
        internal float3 Light;

        internal static float TiltShare(float deployment)
        {
            return math.smoothstep(TiltStart, 1, deployment);
        }

        internal static quaternion Tilt(float3 light, float deployment)
        {
            var normal = math.normalizesafe(light, math.up());
            var axis = math.normalizesafe(math.cross(math.up(), normal), new float3(1, 0, 0));
            var angle = math.acos(math.clamp(normal.y, -1, 1));
            return quaternion.AxisAngle(axis, angle * TiltShare(deployment));
        }
    }

    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(CollectionSystem))]
    [UpdateAfter(typeof(EngineExhaustSystem))]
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
                Bodies = SystemAPI.GetComponentLookup<Orbitable>(true),
                Delta = (float)SystemAPI.GetSingleton<GameDynamics>().DeltaTime
            }.ScheduleParallel();
            new FoldJob { Aims = SystemAPI.GetComponentLookup<SolarAim>(true) }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct AimJob : IJobEntity
        {
            public Entity Sun;
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;
            public float Delta;

            public void Execute(ref SolarAim aim, in ShipEnergy energy, in LocalTransform ship)
            {
                var light = Bodies.TryGetComponent(Sun, out var source) && source.Available
                    ? ship.InverseTransformDirection(source.Center - ship.Position)
                    : math.up();
                light = math.normalizesafe(light, math.up());
                // Deployment already eases into and out of the rack. Limit tracking when the source moves.
                if (aim.Deployment == 1 && energy.Deployment == 1)
                {
                    var angle = math.acos(math.clamp(math.dot(aim.Light, light), -1, 1));
                    var limit = math.radians(18f) * Delta;
                    if (angle > limit)
                    {
                        var axis = math.normalizesafe(math.cross(aim.Light, light), math.up());
                        light = math.rotate(quaternion.AxisAngle(axis, limit), aim.Light);
                    }
                }
                aim.Deployment = energy.Deployment;
                aim.Light = light;
            }
        }

        [BurstCompile]
        private partial struct FoldJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<SolarAim> Aims;

            public void Execute(ref LocalTransform transform, in SolarLeaf leaf)
            {
                if (Aims.TryGetComponent(leaf.Ship, out var aim))
                {
                    var light = math.rotate(math.conjugate(leaf.Mount), aim.Light);
                    transform = leaf.Pose(aim.Deployment, SolarAim.Tilt(light, aim.Deployment));
                }
            }
        }
    }
}
