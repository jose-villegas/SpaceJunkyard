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
    internal struct ClaySunlight : IComponentData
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
                AddComponent<ClaySunlight>(GetEntity(TransformUsageFlags.Renderable));
            }
        }
    }

    [UpdateInGroup(typeof(TransformSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LocalToWorldSystem))]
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
            var casters = new NativeList<Sphere>(state.WorldUpdateAllocator);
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

            public void Execute(ref ClaySunlight light, in LocalToWorld transform)
            {
                light.Value = new float4(0, 0, 1, -1);
                if (Range <= 0 || !Bodies.TryGetComponent(Sun, out var source) || !source.Available)
                {
                    return;
                }
                var ray = source.Center - transform.Position;
                var distance = math.lengthsq(ray);
                if (distance > Range * Range)
                {
                    return;
                }
                foreach (var caster in Casters)
                {
                    var offset = caster.Center - transform.Position;
                    // A planet's own mesh is lit by its surface normals.
                    if (math.lengthsq(offset) > 1e-8f && caster.Shadow.Blocks(offset, ray, distance))
                    {
                        return;
                    }
                }
                light.Value = new float4(math.normalizesafe(ray), 1);
            }
        }
    }
}
