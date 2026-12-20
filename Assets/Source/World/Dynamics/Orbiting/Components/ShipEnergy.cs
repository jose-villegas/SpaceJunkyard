using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    public struct ShipEnergy : IComponentData
    {
        public double Capacity;
        public double Remaining;
        public float ChargeRate;
        public float DrainRate;
        public bool Sunlit;

        public readonly bool Powered => Remaining > 0;

        public ShipEnergy(double capacity, float chargeRate, float drainRate)
        {
            Capacity = Remaining = capacity;
            ChargeRate = chargeRate;
            DrainRate = drainRate;
            Sunlit = false;
        }

        internal void Advance(double seconds)
        {
            var rate = Sunlit ? ChargeRate : -DrainRate;
            Remaining = math.clamp(Remaining + rate * seconds, 0, Capacity);
        }
    }
}
