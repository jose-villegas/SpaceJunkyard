namespace SpaceJunkyard.Presentation
{
    // The one switch for less motion on the panels. The rolling numbers and the older icons do not ask it yet.
    internal static class UiMotion
    {
        // For players who want less of it: things may fade or change at once, but nothing travels, turns or bounces. No
        // setting offers it yet.
        internal static bool Reduced { get; set; }
    }
}
