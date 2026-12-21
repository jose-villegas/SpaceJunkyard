using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage
{
    public struct FuelDepot : IComponentData
    {
        public float DockDistance;
        public float FullTankSeconds;

        // The berth leads the station; ejected cells trail it. Reach is the ship's, see ShipDesign.
        public readonly Orbiter Berth(Orbiter station, float reach = 0)
        {
            return station.Offset(StationBerth.Dock(DockDistance, reach) / station.Radius);
        }
    }

    public sealed class FuelDepotAuthoring : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float _dockDistance = 3.5f;
        [SerializeField, Min(1)] private float _fullTankSeconds = 120;

        private sealed class Baker : Baker<FuelDepotAuthoring>
        {
            public override void Bake(FuelDepotAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new FuelDepot
                {
                    DockDistance = authoring._dockDistance,
                    FullTankSeconds = authoring._fullTankSeconds
                });
            }
        }
    }
}
