using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation.Yard.Checks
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
        // Loose parts, wings and the balance are not known yet.
        internal bool Checking;
        internal ShipBalance Balance;
        internal DriveSetup Drive;
        internal float[] Throttles;
        internal YardThrustFault.Reason BalanceFault;
        // Distance calculations spent on the solar wings.
        internal int Work;
        // Boxes searched for contact with melted clay.
        internal int Boxes;
        // Shapes compared with each other for contact.
        internal int Pairs;
        // The work it took to find their closest points.
        internal ContactWork Contacts;

        // Otherwise complete. Halfway through building, an engine whose partner is still to come is nothing wrong.
        internal readonly bool Unbalanced => Missing == ShipNeeds.Balance;
        internal readonly bool Ready => State == LaunchState.Ready;

        // The worst comes first. Some of it is known before the check ends.
        internal readonly LaunchState State
        {
            get
            {
                if (!Loose.IsEmpty || WingsBlocked || Unbalanced)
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

        // What is known at once. The specs still have the balance of an earlier design. A ship check finds the rest.
        internal static ShipInspection Of(in ShipSpecs specs, in YardBudget budget)
        {
            return new ShipInspection { Missing = specs.Missing & ~ShipNeeds.Balance, Over = budget.Over(specs.Price), Checking = true };
        }

        // Once the specs have the balance that the check found. Reach is as in ShipDesign.
        internal void Judge(in ShipSpecs specs, ShipFuel? aboard = null, int cells = 0, float reach = 0)
        {
            Missing = specs.Missing;
            Stranded = specs.Flightworthy && !FirstTrip.CanFinish(specs, reach);
            Dry = specs.Flightworthy && aboard is { } fuel &&
                !FirstTrip.CanReachDepot(specs, fuel.Resize(specs.FuelCapacity), cells, reach);
        }
    }
}
