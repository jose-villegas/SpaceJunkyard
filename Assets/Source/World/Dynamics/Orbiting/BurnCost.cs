using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // What a change of speed costs a craft of any weight: one ship, several joined, or one on its thrusters.
    // Weights are in tonnes and include the fuel aboard. Exhaust is the speed the fuel leaves at, in the units of deltaV.
    internal static class BurnCost
    {
        // Fuel spent by a craft that weighs this much at ignition. Any split of the burn costs the same in total.
        internal static double Spent(double weight, double deltaV, double exhaust)
        {
            return weight * (1 - math.exp(-math.abs(deltaV) / exhaust));
        }

        // Fuel to have at ignition for a craft that has to weigh this much at cutoff. Trips are planned with it from the
        // last burn back to the first, each with the cargo aboard on that leg.
        internal static double Needed(double weightAfter, double deltaV, double exhaust)
        {
            return weightAfter * (math.exp(math.abs(deltaV) / exhaust) - 1);
        }

        // The change of speed this fuel is good for. The fuel is part of the weight.
        internal static double Range(double weight, double fuel, double exhaust)
        {
            return fuel > 0 ? exhaust * math.log(weight / (weight - fuel)) : 0;
        }

        // Engines are rated by the time they take to burn at the rated weight.
        internal static double Seconds(double weight, double ratedSeconds, double ratedWeight)
        {
            return ratedSeconds * weight / ratedWeight;
        }
    }
}
