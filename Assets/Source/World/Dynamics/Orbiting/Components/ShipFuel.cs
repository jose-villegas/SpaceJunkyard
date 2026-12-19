using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // Store the velocity change the engines can still deliver in simulation units.
    public struct ShipFuel : IComponentData
    {
        public double Capacity;
        public double Remaining;

        public ShipFuel(double capacity)
        {
            Capacity = capacity;
            Remaining = capacity;
        }

        internal readonly bool CanSpend(double cost)
        {
            // Replanning a reserved leg after angle wrap can vary by a few ulps.
            return cost <= Remaining + 1e-12;
        }

        internal void Refill(double seconds, double fullTankSeconds)
        {
            Remaining = math.min(Capacity, Remaining + Capacity * seconds / fullTankSeconds);
        }
    }
}
