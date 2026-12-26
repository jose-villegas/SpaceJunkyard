using SpaceJunkyard.World.Garbage;

namespace SpaceJunkyard.Presentation
{
    // When fuel or energy is short. The one rule for the bars, the badges, the fleet and the sounds.
    internal static class RunningLow
    {
        internal const int Low = 20;
        // A battery has to recover this far before it is no longer short.
        private const int Safe = 30;

        internal static bool Fuel(int percent)
        {
            return percent <= Low;
        }

        // A battery runs low in every long shadow, which matters only to a ship with work that waits for it. One that cannot
        // leave is short of energy however full its battery looks.
        internal static bool Energy(CollectionPhase phase, bool flying, int percent, bool stranded, bool before)
        {
            return stranded || Waits(phase, flying) && (percent <= Low || before && percent < Safe);
        }

        // A ship on its way has the energy for braking set aside, and one that is stuck has another trouble.
        private static bool Waits(CollectionPhase phase, bool flying)
        {
            return phase switch
            {
                CollectionPhase.Searching or CollectionPhase.Collecting or CollectionPhase.WaitingForDebris or
                    CollectionPhase.PausedPickup or CollectionPhase.Refueling or CollectionPhase.PausedRefill => true,
                // It keeps this phase in the berth until the cargo is sold.
                CollectionPhase.FlyingToBuyer => !flying,
                _ => false
            };
        }
    }
}
