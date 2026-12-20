using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage
{
    public struct CargoBuyer : IComponentData
    {
        public float DockDistance;
        public int Price;

        public readonly Orbiter Berth(Orbiter station)
        {
            return station.Offset(DockDistance / station.Radius);
        }
    }

    public sealed class CargoBuyerAuthoring : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float _dockDistance = 3.5f;
        [SerializeField, Min(1)] private int _pricePerCell = 10;

        private sealed class Baker : Baker<CargoBuyerAuthoring>
        {
            public override void Bake(CargoBuyerAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new CargoBuyer
                {
                    DockDistance = authoring._dockDistance,
                    Price = authoring._pricePerCell
                });
            }
        }
    }
}
