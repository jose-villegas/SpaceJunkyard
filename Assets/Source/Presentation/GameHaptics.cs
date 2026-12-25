using Shared.Haptics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // What the hand feels, where the device has a motor and its own settings allow it.
    internal static class GameHaptics
    {
        // Short and low, as clay gives way without a click.
        private static readonly HapticPulse Pressed = new(HapticPrimitive.LowTick, 0.6f, 14);
        private static readonly HapticPulse Refused = new(HapticPrimitive.Thud, 0.35f, 60);

        private static Haptics _haptics;

        internal static void Press()
        {
            _haptics?.Play(Pressed);
        }

        internal static void Refuse()
        {
            _haptics?.Play(Refused);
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
