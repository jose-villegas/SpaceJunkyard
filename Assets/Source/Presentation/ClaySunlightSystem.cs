using SpaceJunkyard.Tools.Camera;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    [MaterialProperty("_SolarLight")]
    public struct ClaySunlight : IComponentData
    {
        public float4 Value;
    }

    [MaterialProperty("_SolarOccluder")]
    public struct ClayOccluder : IComponentData
    {
        public float4 Value;
    }

    internal sealed class ClaySunlightBaker : Baker<MeshRenderer>
    {
        public override void Bake(MeshRenderer authoring)
        {
            var material = authoring.sharedMaterial;
            DependsOn(material);
            if (material != null && material.HasProperty("_SolarLight"))
            {
                var entity = GetEntity(TransformUsageFlags.Renderable);
                AddComponent<ClaySunlight>(entity);
                AddComponent<ClayOccluder>(entity);
            }
        }
    }

    [UpdateInGroup(typeof(TransformSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LocalToWorldSystem))]
    [UpdateAfter(typeof(CameraTrackerSystem))]
    internal partial struct ClaySunlightSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<ClaySunlight>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingletonEntity<Sunlight>(out var sun);
            // Share the final world centers across the clay parts, stations and debris.
            var casters = new NativeList<Sphere>(16, state.WorldUpdateAllocator);
            new GatherJob { Casters = casters }.Schedule();
            new LightJob
            {
                Sun = sun,
                Range = sun == Entity.Null ? 0 : SystemAPI.GetComponent<Sunlight>(sun).Range,
                Bodies = SystemAPI.GetComponentLookup<Orbitable>(true),
                Casters = casters
            }.ScheduleParallel();
        }

        private struct Sphere
        {
            public float3 Center;
            public ShadowCaster Shadow;
        }

        [BurstCompile]
        private partial struct GatherJob : IJobEntity
        {
            public NativeList<Sphere> Casters;

            public void Execute(in ShadowCaster shadow, in Orbitable body)
            {
                if (body.Available)
                {
                    Casters.Add(new Sphere { Center = body.Center, Shadow = shadow });
                }
            }
        }

        [BurstCompile]
        private partial struct LightJob : IJobEntity
        {
            public Entity Sun;
            public float Range;
            [ReadOnly] public ComponentLookup<Orbitable> Bodies;
            [ReadOnly] public NativeList<Sphere> Casters;

            public void Execute(ref ClaySunlight light, ref ClayOccluder occluder, in LocalToWorld transform,
                in RenderBounds bounds)
            {
                light = default;
                occluder = default;
                if (Range <= 0 || !Bodies.TryGetComponent(Sun, out var source) || !source.Available)
                {
                    return;
                }
                var ray = source.Center - transform.Position;
                var distance = math.lengthsq(ray);
                if (distance <= 0 || distance > Range * Range)
                {
                    return;
                }
                light.Value = new float4(source.Center, 1);
                var box = AABB.Transform(transform.Value, bounds.Value);
                var extent = math.length(box.Extents + math.abs(box.Center - transform.Position));
                // Send only the deepest intersecting shadow to the vertex shader. This keeps
                // a moon's shadow local on Earth without a per-vertex loop over every body.
                var closest = float.MaxValue;
                foreach (var caster in Casters)
                {
                    var offset = caster.Center - transform.Position;
                    if (math.lengthsq(offset) < 1e-8f)
                    {
                        light.Value.w = 2;
                        continue;
                    }
                    var radius = caster.Shadow.Radius;
                    var reach = radius * 1.03f + extent;
                    var separation = ShadowCaster.SeparationSquared(offset, ray, distance);
                    if (separation >= reach * reach)
                    {
                        continue;
                    }
                    var clearance = math.sqrt(separation) - radius;
                    if (clearance < closest)
                    {
                        closest = clearance;
                        occluder.Value = new float4(caster.Center, radius);
                    }
                }
            }
        }
    }
}
