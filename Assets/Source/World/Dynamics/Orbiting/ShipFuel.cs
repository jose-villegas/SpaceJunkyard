using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // An amount of fuel. How far it takes a ship depends on the ship's weight.
    public struct ShipFuel : IComponentData
    {
        public double Capacity;
        public double Remaining;

        public ShipFuel(double capacity)
        {
            Capacity = capacity;
            Remaining = capacity;
        }

        // Rounding while it fills does not count.
        internal readonly bool Full => Remaining >= Capacity - 1e-9;

        internal readonly bool CanSpend(double cost)
        {
            // A long burn in thousands of short steps rounds as often. A reserve that only just fits must still do.
            return cost <= Remaining + 1e-9;
        }

        // Keeps the level, not the amount, so trading tanks back and forth never produces fuel. A ship from a saved game may
        // have more aboard than its tank holds.
        internal readonly ShipFuel Resize(double capacity)
        {
            return new ShipFuel(capacity) { Remaining = Capacity > 0 ? capacity * math.min(1, Remaining / Capacity) : 0 };
        }

        internal void Add(double amount)
        {
            Remaining = math.min(Capacity, Remaining + amount);
        }
    }
}
