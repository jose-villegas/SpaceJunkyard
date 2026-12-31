using Unity.Entities;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Models
{
    // Which effects of a planet are drawn. All of them are read from here and nowhere else.
    internal struct PlanetEffects
    {
        private static readonly int AirOff = Shader.PropertyToID("_PlanetAirOff");
        private static readonly GlobalKeyword Plain = GlobalKeyword.Create("_PLANET_PLAIN");

        private static PlanetEffects _current = All;

        // Coasts and glazed water from the map in every pixel, otherwise colours that blend from corner to corner. Coasts jump, so
        // only between two screens.
        public bool Map;
        // The glowing edge. Can fade while playing.
        public bool Air;
        // They come and go at once, so only between two screens.
        public bool Clouds;

        internal static PlanetEffects All => new() { Map = true, Air = true, Clouds = true };

        internal static PlanetEffects Current
        {
            get => _current;
            set
            {
                _current = value;
                Shader.SetKeyword(Plain, !value.Map);
                Shader.SetGlobalFloat(AirOff, value.Air ? 0 : 1);
            }
        }
    }

    internal struct PlanetCloud : IComponentData
    {
    }

    internal sealed class PlanetCloudBaker : Baker<MeshRenderer>
    {
        public override void Bake(MeshRenderer authoring)
        {
            var material = authoring.sharedMaterial;
            DependsOn(material);
            if (material != null && material.IsKeywordEnabled("_CLOUDS"))
            {
                AddComponent<PlanetCloud>(GetEntity(TransformUsageFlags.Renderable));
            }
        }
    }

    // Without clouds nothing of them is drawn, not even their corners.
    [UpdateInGroup(typeof(PresentationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(BeginPresentationEntityCommandBufferSystem))]
    internal partial struct PlanetCloudSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PlanetCloud>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var drawn = PlanetEffects.Current.Clouds;
            foreach (var mesh in SystemAPI.Query<EnabledRefRW<MaterialMeshInfo>>().WithAll<PlanetCloud>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
            {
                if (mesh.ValueRO != drawn)
                {
                    mesh.ValueRW = drawn;
                }
            }
        }
    }
}
