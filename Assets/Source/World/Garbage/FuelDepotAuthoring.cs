using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage
{
    public struct FuelDepot : IComponentData
    {
        public float DockDistance;
        public float FullTankSeconds;
        // This station's own, for each unit that ShipFuel counts. It may give fuel away.
        public float Price;

        // Whole dollars, rounded up. The last digits of a sum are no dollar.
        internal static long Bill(double amount, double price)
        {
            return (long)math.ceil(math.max(0, amount * price - 1e-6));
        }

        // Fills the tank, or puts in what the cash buys.
        internal readonly (double Amount, long Bill) Sell(in ShipFuel tank, long cash)
        {
            var free = math.max(0, tank.Capacity - tank.Remaining);
            var bill = Bill(free, Price);
            if (bill <= math.max(0, cash))
            {
                return (free, bill);
            }
            return cash > 0 ? (cash / (double)Price, cash) : default;
        }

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
        [SerializeField, Min(0)] private float _price = 600;

        private sealed class Baker : Baker<FuelDepotAuthoring>
        {
            public override void Bake(FuelDepotAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new FuelDepot
                {
                    DockDistance = authoring._dockDistance,
                    FullTankSeconds = authoring._fullTankSeconds,
                    Price = authoring._price
                });
            }
        }
    }
}
