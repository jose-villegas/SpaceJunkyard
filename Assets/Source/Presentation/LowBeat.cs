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
        private double _answer = double.NegativeInfinity;
        private bool _strong;

        internal bool Low { get; private set; }
        internal bool Beating { get; private set; }
        // The first beat is the stronger one, as something has changed.
        internal bool First { get; private set; }
        internal bool Forced { get; private set; }
        internal bool Answering => !double.IsNegativeInfinity(_answer);
        internal bool RisingAnswer { get; private set; }
        internal float RiseFrom { get; private set; }

        internal void Show(bool low, double now)
        {
            if (low && !Low && !Beating && !Answering)
            {
                _round = At(now);
            }
            Low = low;
        }

        internal void Answer(double now, float from)
        {
            _strong = Low && (Beating || Answering);
            RiseFrom = Math.Clamp(from, 0, 1);
            _answer = now - Swing * Math.Acos(1 - 2 * RiseFrom) / (2 * Math.PI);
        }

        // Another ship is in view, or a panel that was closed. What is low there is no news, so it joins in with the next beat,
        // without the stronger one.
        internal void Meet(double now)
        {
            Beating = false;
            _answer = double.NegativeInfinity;
            Forced = RisingAnswer = false;
            _round = _met = At(now);
        }

        // From 0, at rest, to 1 at the top.
        internal float Height(double now)
        {
            if (Answering)
            {
                var age = now - _answer;
                var duration = _strong ? Swing : Round + Swing;
                if (age < duration)
                {
                    Forced = _strong;
                    First = !_strong && age < Swing;
                    RisingAnswer = age < Swing / 2;
                    return age < Swing ? SwingAt(age) : SwingAt(age - Round);
                }

                // Leave a little air before joining the other bars on their next beat.
                _round = _met = (long)Math.Ceiling((_answer + duration + 0.2) / Round) - 1;
                _answer = double.NegativeInfinity;
                Beating = First = Forced = RisingAnswer = false;
            }

            var round = At(now);
            if (round < _round)
            {
                return 0;
            }
            if (round != _round)
            {
                First = Low && !Beating && _met != round - 1;
                Beating = Low;
                _round = round;
            }
            return Beating ? SwingAt(now - round * Round) : 0;
        }

        private static float SwingAt(double time)
        {
            return time is > 0 and < Swing ? (float)((1 - Math.Cos(2 * Math.PI * time / Swing)) / 2) : 0;
        }

        private static long At(double now)
        {
            return (long)Math.Floor(now / Round);
        }
    }
}
