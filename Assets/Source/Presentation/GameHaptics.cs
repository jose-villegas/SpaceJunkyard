using Shared.Haptics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // What the hand feels, where the device has a motor. The phone's own switch for touch feedback does not silence it.
    internal static class GameHaptics
    {
        // Chosen by hand on a phone, at full intensity. Clay gives way, then ends in a small click.
        private static readonly HapticPattern Pressed = new(new HapticPulse(HapticPrimitive.LowTick, 1, 14),
            new HapticPulse(HapticPrimitive.Click, 0.35f, 12));
        private static readonly HapticPulse Refused = new(HapticPrimitive.Thud, 0.8f, 60);

        private static Haptics _haptics;

        internal static void Press()
        {
            _haptics?.Play(Pressed);
        }

        internal static void Refuse()
        {
            // The press that asked for it may still run, and is stronger.
            _haptics?.Play(Refused, urgent: true);
        }

        internal static void Use(Haptics haptics)
        {
            _haptics = haptics;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            Use(new Haptics());
        }
    }
}
