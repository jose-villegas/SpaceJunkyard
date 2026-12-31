namespace SpaceJunkyard.Presentation.Yard
{
    // What the dock may cost. YardDock reads it in one place and follows a change at once, so that the game's own quality
    // values can take over from here. No step hides anything the player needs.
    internal readonly struct DockQuality
    {
        internal static readonly DockQuality Full = new(true, 0);
        // A soft spot below the ship instead of its shadow, and a picture of half the width and height.
        internal static readonly DockQuality Least = new(false, 1);

        internal readonly bool ShipShadow;
        // How often the picture's sides are halved.
        internal readonly int Halvings;

        internal static DockQuality Current { get; set; } = Full;

        internal DockQuality(bool shipShadow, int halvings)
        {
            (ShipShadow, Halvings) = (shipShadow, halvings);
        }
    }
}
