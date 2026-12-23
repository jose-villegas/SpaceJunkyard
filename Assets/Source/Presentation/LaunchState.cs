namespace SpaceJunkyard.Presentation
{
    // What the button that ends the work in the yard says about the design.
    internal enum LaunchState
    {
        Checking,
        // Built so that it cannot fly: a loose part, or wings with no room.
        Wrong,
        Over,
        // Nothing wrong with it so far, but it cannot do its work yet.
        Unfinished,
        Ready
    }
}
