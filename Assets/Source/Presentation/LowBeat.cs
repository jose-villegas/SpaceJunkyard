using System;

namespace SpaceJunkyard.Presentation
{
    // The beat of what runs low, from one clock for all, so that whatever pulses does so together. It starts with a beat, and
    // a beat that runs is always finished.
    internal sealed class LowBeat
    {
        // One beat with its rest, and how long it goes up and down, in seconds.
        internal const double Round = 1.35;
        internal const double Swing = 0.95;

        private long _round;
        private long _met = -2;

        internal bool Low { get; private set; }
        internal bool Beating { get; private set; }
        // The first beat is the stronger one, as something has changed.
        internal bool First { get; private set; }

        internal void Show(bool low, double now)
        {
            if (low && !Low && !Beating)
            {
                _round = At(now);
            }
            Low = low;
        }

        // Another ship is in view, or a panel that was closed. What is low there is no news, so it joins in with the next beat,
        // without the stronger one.
        internal void Meet(double now)
        {
            Beating = false;
            _round = _met = At(now);
        }

        // From 0, at rest, to 1 at the top.
        internal float Height(double now)
        {
            var round = At(now);
            if (round != _round)
            {
                First = Low && !Beating && _met != round - 1;
                Beating = Low;
                _round = round;
            }
            var time = now - round * Round;
            return Beating ? Once(time) : 0;
        }

        internal static float Once(double time)
        {
            return time >= Swing ? 0 : (float)((1 - Math.Cos(2 * Math.PI * time / Swing)) / 2);
        }

        private static long At(double now)
        {
            return (long)Math.Floor(now / Round);
        }
    }
}
