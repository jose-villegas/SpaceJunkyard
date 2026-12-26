namespace SpaceJunkyard.Presentation
{
    // How long things on the panels move, in seconds of real time, and the one switch for less of it. The rolling numbers and
    // the older icons do not ask either yet.
    internal static class UiMotion
    {
        // What leaves, and colours.
        internal const float Short = 0.15f;
        // What comes, and numbers.
        internal const float Middle = 0.2f;
        // What travels or turns.
        internal const float Long = 0.25f;

        // For players who want less of it: things may fade or change at once, but nothing travels, turns or bounces. No
        // setting offers it yet.
        internal static bool Reduced { get; set; }
    }
}
