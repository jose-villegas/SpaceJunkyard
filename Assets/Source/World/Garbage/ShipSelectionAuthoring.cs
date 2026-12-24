using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;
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
        [SerializeField, Tooltip("New ships are copies of this one.")] private CollectorAuthoring _ship;
        [SerializeField, Tooltip("What new ships orbit.")] private GameObject _body;
        [SerializeField] private Economy _economy;

        private sealed class Baker : Baker<ShipSelectionAuthoring>
        {
            public override void Bake(ShipSelectionAuthoring authoring)
            {
                var selection = GetEntity(TransformUsageFlags.None);
                AddComponent<ShipSelection>(selection);
                var economy = DependsOn(authoring._economy);
                if (authoring._ship == null || authoring._body == null || economy == null)
                {
                    return;
                }
                var orbit = GetComponent<OrbiterAuthoring>(authoring._ship);
                AddComponent(selection, new ShipSlip
                {
                    Prefab = GetEntity(authoring._ship, TransformUsageFlags.Dynamic),
                    Body = GetEntity(authoring._body, TransformUsageFlags.Dynamic),
                    Start = new Orbiter(orbit.Radius, orbit.InitialAngle),
                    MostShips = economy.MostShips
                });
            }
        }
    }
}
