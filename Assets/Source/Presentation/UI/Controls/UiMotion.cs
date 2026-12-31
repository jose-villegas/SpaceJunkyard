using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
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
        // How large a thing is as it starts to grow, and as the last of it goes.
        internal const float Small = 0.4f;
        // What follows a goal has covered 95 % of the way by then, which is three times its decay.
        private const float Settle = 0.2f;
        private const float Decays = 3;

        // For players who want less of it: things may fade or change at once, but nothing travels, turns or bounces. No
        // setting offers it yet.
        internal static bool Reduced { get; set; }

        // How much of the way left to go this frame, for what follows a goal that may move at any time. It never goes past it.
        internal static float Follow(float seconds)
        {
            return Reduced ? 1 : 1 - Mathf.Exp(-Decays / Settle * Mathf.Clamp(seconds, 0, GlideValue.LongestFrame));
        }

        // The size of something that has grown this far.
        internal static float Size(float share)
        {
            return Mathf.Lerp(Small, 1, share);
        }

        // The same as a style.
        internal static StyleScale Grown(float share)
        {
            return new Scale(Vector2.one * Size(share));
        }

        // How much of it can be seen. It is all there well before it has its size, unless fading is all it does.
        internal static StyleFloat Seen(float share)
        {
            return Reduced ? share : Mathf.Min(1, 2 * share);
        }
    }
}
