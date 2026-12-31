using SpaceJunkyard.World.Ships;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Models
{
    public sealed class EngineExhaustAuthoring : MonoBehaviour
    {
        [SerializeField] private Vector3[] _nozzles;
        [SerializeField, Min(0.1f)] private float _seconds = 1.6f;
        [SerializeField] private ShipCatalog _catalog;
        [SerializeField] private TextAsset _design;

        private sealed class Baker : Baker<EngineExhaustAuthoring>
        {
            public override void Bake(EngineExhaustAuthoring authoring)
            {
                var ship = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(ship, new EngineExhaust { Duration = authoring._seconds });
                var nozzles = AddBuffer<EngineNozzle>(ship);
                var engines = AddBuffer<ShipEngine>(ship);
                var setup = BuiltIn(authoring);
                AddComponent(ship, setup.Drive);
                if (setup.Engines == null)
                {
                    return;
                }
                for (var i = 0; i < setup.Engines.Length; i++)
                {
                    var engine = setup.Engines[i];
                    engines.Add(engine);
                    nozzles.Add(EngineNozzle.At(authoring._nozzles[i], -engine.Direction, i));
                }
            }

            private DriveSetup BuiltIn(EngineExhaustAuthoring authoring)
            {
                var catalog = DependsOn(authoring._catalog);
                var design = DependsOn(authoring._design);
                if (catalog == null || design == null)
                {
                    return default;
                }
                var blueprint = JsonUtility.FromJson<ShipBlueprint>(design.text);
                var job = new ShipBalanceJob(blueprint, catalog);
                var drive = job.Drive(false);
                job.Dispose(default);
                if (authoring._nozzles == null || authoring._nozzles.Length != drive.Engines.Length)
                {
                    Debug.LogError("The authored ship needs one exhaust position per engine.", authoring);
                    return default;
                }
                return drive;
            }
        }
    }

    [InternalBufferCapacity(2)]
    internal struct EngineNozzle : IBufferElementData
    {
        private const float LeastLength = 0.15f;
        private const float FullLength = 4.7f;
        private const float BoosterRadius = 0.36f;

        // In the clay frame, before the ship's heading or the frame's scale.
        internal float3 Root;
        // Of the opening, which stays as it is when the engine leans its push.
        internal float3 Direction;
        internal float Radius;
        // How far in front of the root the clay ends.
        internal float Rim;
        internal int Engine;

        internal static float Length(float throttle)
        {
            return throttle > 0 ? FullLength * math.lerp(LeastLength, 1, throttle) : 0;
        }

        internal static EngineNozzle At(float3 root, float3 direction, int engine, float rim = 0)
        {
            return new EngineNozzle
            {
                Root = root, Direction = direction, Radius = BoosterRadius, Engine = engine, Rim = math.max(0, rim)
            };
        }
    }

}
