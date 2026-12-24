using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    // Everything that keeps a design on the ground.
    internal struct ShipInspection
    {
        internal ShipNeeds Missing;
        internal long Over;
        // Places in the blueprint's parts list.
        internal PartSet Loose;
        internal bool WingsBlocked;
        internal bool Stranded;
        // The fuel aboard a ship in service would not reach a depot.
        internal bool Dry;
        // Loose parts and wings are not known yet.
        internal bool Checking;
        // Distance calculations spent on the solar wings.
        internal int Work;
        // Boxes searched for contact with melted clay.
        internal int Boxes;
        // Shapes compared with each other for contact.
        internal int Pairs;
        // The work it took to find their closest points.
        internal ContactWork Contacts;

        internal readonly bool Ready => State == LaunchState.Ready;

        // The worst comes first. Some of it is known before the check ends.
        internal readonly LaunchState State
        {
            get
            {
                if (!Loose.IsEmpty || WingsBlocked)
                {
                    return LaunchState.Wrong;
                }
                if (Over > 0)
                {
                    return LaunchState.Over;
                }
                if (Missing != ShipNeeds.None || Stranded || Dry)
                {
                    return LaunchState.Unfinished;
                }
                return Checking ? LaunchState.Checking : LaunchState.Ready;
            }
        }

        // What the specs alone can tell. A ship check adds the rest. Reach is as in ShipDesign.
        internal static ShipInspection Of(in ShipSpecs specs, in YardBudget budget, ShipFuel? aboard = null, int cells = 0,
            float reach = 0)
        {
            return new ShipInspection
            {
                Missing = specs.Missing,
                Over = budget.Over(specs.Price),
                Stranded = specs.Flightworthy && !FirstTrip.CanFinish(specs, reach),
                Dry = specs.Flightworthy && aboard is { } fuel &&
                    !FirstTrip.CanReachDepot(specs, fuel.Resize(specs.FuelCapacity), cells, reach),
                Checking = true
            };
        }
    }
}
