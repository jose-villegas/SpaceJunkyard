using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    // Everything that keeps a design on the ground.
    internal struct ShipInspection
    {
        internal ShipNeeds Missing;
        internal long Over;
        // One bit for each entry in the blueprint's parts list.
        internal uint Loose;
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

        internal readonly bool Ready =>
            !Checking && Missing == ShipNeeds.None && Over <= 0 && Loose == 0 && !WingsBlocked && !Stranded && !Dry;

        // What the specs alone can tell. A ship check adds the rest.
        internal static ShipInspection Of(in ShipSpecs specs, in YardBudget budget, ShipFuel? aboard = null)
        {
            return new ShipInspection
            {
                Missing = specs.Missing,
                Over = budget.Over(specs.Price),
                Stranded = specs.Flightworthy && !FirstTrip.CanFinish(specs),
                Dry = specs.Flightworthy && aboard is { } fuel &&
                    !FirstTrip.CanReachDepot(specs, fuel.Resize(specs.FuelCapacity)),
                Checking = true
            };
        }
    }
}
