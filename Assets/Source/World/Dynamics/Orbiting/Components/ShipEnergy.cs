using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    public struct ShipEnergy : IComponentData
    {
        private readonly double _foldSeconds;
        public double Capacity;
        public double Remaining;
        public float ChargeRate;
        public float DrainRate;
        // What every ignition takes.
        public double Ignition;
        public bool Sunlit;
        // Set aside for the second burn of the trip under way. Darkness cannot drain it.
        internal double Kept;
        internal double OpenSeconds;
        internal bool Recovering;
        internal PowerInterval Interval;

        internal readonly double FoldSeconds => _foldSeconds;
        public readonly bool Powered => Remaining > 0;
        // A trip needs both its burns. Only then may it begin.
        internal readonly bool CanDepart => Powered && Remaining >= 2 * Ignition;
        public readonly float Deployment => _foldSeconds > 0 ? (float)(OpenSeconds / _foldSeconds) : 0;

        public ShipEnergy(double capacity, float chargeRate, float drainRate, double foldSeconds = 0)
        {
            this = default;
            Capacity = Remaining = capacity;
            ChargeRate = chargeRate;
            DrainRate = drainRate;
            OpenSeconds = _foldSeconds = math.max(0, foldSeconds);
        }

        // Takes over new equipment without charging it or moving the panels.
        internal readonly ShipEnergy Fit(ShipEnergy next)
        {
            next.Remaining = math.min(next.Capacity, Remaining);
            next.OpenSeconds = math.min(next.OpenSeconds, OpenSeconds);
            next.Kept = Kept;
            next.Sunlit = Sunlit;
            next.Recovering = Recovering;
            next.Interval = Interval;
            return next;
        }

        // Pays for the first burn of a trip and sets the second one aside.
        internal bool TryDepart()
        {
            if (!CanDepart)
            {
                return false;
            }
            Remaining -= Ignition;
            Kept = Ignition;
            return true;
        }

        internal void Advance(double start, double end, double4 burns)
        {
            if (start < burns.w)
            {
                var until = math.min(end, burns.w);
                if (start <= burns.y)
                {
                    Approach(start, math.min(until, burns.x), burns.x);
                }
                Approach(math.max(start, burns.y), math.min(until, burns.z), burns.z);
                if (!Sunlit)
                {
                    Drain(until - start);
                }
                if (until >= burns.z)
                {
                    Remaining -= Kept;
                    Kept = 0;
                }
                start = until;
            }
            if (end > start)
            {
                InOrbit(end - start);
            }
        }

        private void Approach(double start, double end, double ignition)
        {
            if (start < end)
            {
                Coast(end - start, ignition - end);
            }
            if (end >= ignition)
            {
                OpenSeconds = 0;
            }
        }

        private void Coast(double seconds, double untilBurn)
        {
            // Only the plateau between unfolding and the next fold can generate power.
            var opening = _foldSeconds - OpenSeconds;
            var closing = math.max(0, _foldSeconds - untilBurn);
            OpenSeconds = math.min(math.min(OpenSeconds + seconds, _foldSeconds), untilBurn);
            if (Sunlit)
            {
                var charging = math.max(0, seconds - opening - closing);
                Remaining = math.min(Capacity, Remaining + ChargeRate * charging);
            }
        }

        private void InOrbit(double seconds)
        {
            if (!Interval.StowOnArrival)
            {
                Recovering = false;
                Coast(seconds, double.PositiveInfinity);
                if (!Sunlit)
                {
                    Drain(seconds);
                }
                return;
            }

            if (Recovering || !Powered)
            {
                seconds -= Recover(seconds);
            }
            var powered = Sunlit ? seconds : math.min(seconds, Remaining / DrainRate);
            var work = powered - OpenSeconds;
            // A cell settling during recovery must wait for the fold to finish.
            Interval.Add(powered - math.max(0, work), math.max(0, work), powered > 0 && work >= 0);
            OpenSeconds = math.max(0, OpenSeconds - powered);
            if (!Sunlit)
            {
                Drain(powered);
                if (seconds > powered)
                {
                    Recover(seconds - powered);
                }
            }
        }

        private double Recover(double seconds)
        {
            // Coast long enough to survive a fold in shadow, even at the edge of an eclipse.
            var reserve = math.min(Capacity, DrainRate * math.max(1, _foldSeconds));
            var needed = _foldSeconds - OpenSeconds + (reserve - Remaining) / ChargeRate;
            var coast = Sunlit ? math.min(needed, seconds) : seconds;
            Coast(coast, double.PositiveInfinity);
            if (!Sunlit)
            {
                Drain(coast);
            }
            Recovering = !Sunlit || coast < needed;
            Interval.Add(coast, 0, false);
            return coast;
        }

        private void Drain(double seconds)
        {
            Remaining = math.max(Kept, Remaining - DrainRate * seconds);
        }
    }

    // Work uses powered time after arrival. Cell readiness still uses the shared simulation clock.
    internal struct PowerInterval
    {
        internal double WorkSeconds;
        // Since the ship last worked.
        internal double Unavailable;
        // The work in order, each stretch with the rest before it. The longest step is 40 seconds. Opening and folding the wings
        // takes 16 of them for each blackout, and charging 2 with two sets of wings, so a battery has time for two, not for three.
        internal FixedList128Bytes<double2> Stretches;
        internal bool StartedPowered;
        internal bool Sampled;
        internal bool StowOnArrival;
        internal bool MissedLaunch;

        internal PowerInterval(bool powered, double seconds = 0)
        {
            StartedPowered = powered;
            WorkSeconds = powered ? seconds : 0;
            Unavailable = 0;
            Stretches = default;
            if (WorkSeconds > 0)
            {
                Stretches.Add(new double2(0, WorkSeconds));
            }
            Sampled = true;
            StowOnArrival = false;
            MissedLaunch = false;
        }

        // First a rest, then work. Able tells whether the ship could work at the end, even if no time was left for it.
        internal void Add(double rest, double work, bool able)
        {
            Unavailable += rest;
            if (!able)
            {
                return;
            }
            var last = Stretches.Length - 1;
            // Only a step far longer than any in the game could fill the list. Its last stretches then count as one.
            if (last < 0 || (Unavailable > 0 && Stretches.Length < Stretches.Capacity))
            {
                Stretches.Add(new double2(Unavailable, work));
            }
            else
            {
                Stretches[last] += new double2(0, work);
            }
            WorkSeconds += work;
            Unavailable = 0;
        }

        // Seconds from the end of this stretch to the end of the last one.
        internal readonly double After(int stretch)
        {
            var seconds = 0.0;
            for (var i = stretch + 1; i < Stretches.Length; i++)
            {
                seconds += math.csum(Stretches[i]);
            }
            return seconds;
        }
    }
}
