using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage
{
    public struct ShipSelection : IComponentData
    {
        public Entity Ship;

        internal readonly Entity Resolve(EntityManager manager)
        {
            if (!manager.HasComponent<Collector>(Ship) || !manager.IsEnabled(Ship) ||
                manager.HasComponent<Prefab>(Ship) || !manager.HasComponent<LocalToWorld>(Ship) ||
                !manager.HasComponent<Orbiter>(Ship) || !manager.HasComponent<OrbitTransfer>(Ship) ||
                !manager.HasComponent<ShipFuel>(Ship) || !manager.HasComponent<ShipEnergy>(Ship) ||
                !manager.HasComponent<ShipCargo>(Ship))
            {
                return Entity.Null;
            }
            return Ship;
        }
    }

    public sealed class ShipSelectionAuthoring : MonoBehaviour
    {
        [SerializeField] private CollectorAuthoring _initialShip;

        private sealed class Baker : Baker<ShipSelectionAuthoring>
        {
            public override void Bake(ShipSelectionAuthoring authoring)
            {
                var selection = GetEntity(TransformUsageFlags.None);
                var ship = authoring._initialShip == null
                    ? Entity.Null
                    : GetEntity(authoring._initialShip.gameObject, TransformUsageFlags.Dynamic);
                AddComponent(selection, new ShipSelection { Ship = ship });
            }
        }
    }
}
