#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation.Yard
{
    internal sealed partial class ShipyardHud
    {
        // The next look at the design shows it.
        internal void ChangeBudget(in YardBudget budget)
        {
            _budget = budget;
        }

    }
}
#endif
