using Unity.Entities;
using Unity.Rendering;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Which effects of a planet are drawn. All of them are read from here and nowhere else.
    internal struct PlanetEffects
    {
        private static readonly int Off = Shader.PropertyToID("_PlanetOff");

        private static PlanetEffects _current = All;

        // Colours from the map in every pixel, otherwise only at the corners. Coasts jump, so only between two screens.
        public bool Map;
        // Shelf, depth, sun spot and the line along the coast, otherwise two flat blues. Can fade while playing.
        public bool Water;
        // The glowing edge. Can fade while playing.
        public bool Air;
        // They come and go at once, so only between two screens.
        public bool Clouds;

        internal static PlanetEffects All => new() { Map = true, Water = true, Air = true, Clouds = true };

        internal static PlanetEffects Current
        {
            get => _current;
            set
            {
                _current = value;
                Shader.SetGlobalVector(Off, new Vector4(value.Map ? 0 : 1, value.Water ? 0 : 1, value.Air ? 0 : 1, 0));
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
