namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // What the button that ends the work in the yard says about the design.
    internal enum LaunchState
    {
        Checking,
        // Built so that it cannot fly: a loose part, wings with no room, or no balanced push.
        Wrong,
        Over,
        // Nothing wrong with it so far, but it cannot do its work yet.
        Unfinished,
        Ready
    }
}
