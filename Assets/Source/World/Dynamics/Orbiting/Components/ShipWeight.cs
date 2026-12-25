using Unity.Entities;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // What a ship weighs in tonnes, and what its burns cost for that reason. The numbers come from the Economy asset.
    public struct ShipWeight : IComponentData
    {
        // Its parts, with empty tanks and an empty hold.
        public double Dry;
        public double PerCell;
        // For each unit that ShipFuel counts.
        public double PerFuel;
        public double Exhaust;
        // The weight at which boosters burn for as long as the catalog says.
        public double Rated;

        // A balance also asks for holds that are half full, whatever they hold.
        internal readonly double Total(double cells, double fuel)
        {
            return Dry + cells * PerCell + fuel * PerFuel;
        }

        internal readonly double Spent(double deltaV, int cells, double fuel)
        {
            return BurnCost.Spent(Total(cells, fuel), deltaV, Exhaust) / PerFuel;
        }

        // Fuel to set off with, so that this much is left after the burns.
        internal readonly double Needed(double deltaV, int cells, double left = 0)
        {
            return left + BurnCost.Needed(Total(cells, left), deltaV, Exhaust) / PerFuel;
        }

        internal readonly double Range(int cells, double fuel)
        {
            return BurnCost.Range(Total(cells, fuel), fuel * PerFuel, Exhaust);
        }

        internal readonly double BurnSeconds(double ratedSeconds, int cells, double fuel)
        {
            return BurnCost.Seconds(Total(cells, fuel), ratedSeconds, Rated);
        }
    }
}
