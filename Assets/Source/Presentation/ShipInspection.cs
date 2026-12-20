using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Presentation
{
    // Everything that keeps a design on the ground.
    internal struct ShipInspection
    {
        internal ShipNeeds Missing;
        internal int Over;
        // One bit for each entry in the blueprint's parts list.
        internal uint Loose;
        internal bool WingsBlocked;
        internal bool Stranded;
        // Loose parts and wings are not known yet.
        internal bool Checking;
        // Distance calculations spent on the solar wings.
        internal int Work;

        internal readonly bool Ready =>
            !Checking && Missing == ShipNeeds.None && Over <= 0 && Loose == 0 && !WingsBlocked && !Stranded;

        // What the specs alone can tell. A ship check adds the rest.
        internal static ShipInspection Of(in ShipSpecs specs, int funds)
        {
            return new ShipInspection
            {
                Missing = specs.Missing,
                Over = specs.Price - funds,
                Stranded = specs.Flightworthy && !FirstTrip.CanFinish(specs),
                Checking = true
            };
        }
    }
}
