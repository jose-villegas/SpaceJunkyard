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
        [SerializeField, Min(1)] private float _transferSpeed = 36;

        private sealed class Baker : Baker<CollectorAuthoring>
        {
            public override void Bake(CollectorAuthoring authoring)
            {
                var ship = GetEntity(TransformUsageFlags.Dynamic);
                var orbit = GetComponent<OrbiterAuthoring>();
                AddComponent<OrbitTransfer>(ship);
                AddComponent<CollectRequest>(ship);
                AddComponent(ship, new Collector
                {
                    Body = GetEntity(orbit.Body, TransformUsageFlags.Dynamic),
                    Price = authoring._price,
                    SecondsPerPiece = authoring._secondsPerPiece,
                    TransferSpeed = authoring._transferSpeed
                });
            }
        }
    }
}
