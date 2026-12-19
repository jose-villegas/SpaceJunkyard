using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage
{
    [RequireComponent(typeof(OrbiterAuthoring))]
    public sealed class CollectorAuthoring : MonoBehaviour
    {
        [SerializeField, Min(1)] private int _price = 10;
        [SerializeField, Min(0.01f)] private float _secondsPerPiece = 0.3f;
        [SerializeField, Min(0.1f)] private float _burnSeconds = 8;
        [SerializeField, Min(0.001f)] private float _fuelCapacity = 0.15f;

        private sealed class Baker : Baker<CollectorAuthoring>
        {
            public override void Bake(CollectorAuthoring authoring)
            {
                var ship = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent<OrbitTransfer>(ship);
                AddComponent(ship, new ShipFuel(authoring._fuelCapacity));
                AddComponent<CollectRequest>(ship);
                AddComponent(ship, new Collector
                {
                    Price = authoring._price,
                    SecondsPerPiece = authoring._secondsPerPiece,
                    BurnSeconds = authoring._burnSeconds
                });
            }
        }
    }
}
