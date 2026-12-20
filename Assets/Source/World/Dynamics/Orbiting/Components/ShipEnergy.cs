using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    public struct ShipEnergy : IComponentData
    {
        public double Capacity;
        public double Remaining;
        public float ChargeRate;
        public float DrainRate;
        public bool Sunlit;
        internal PowerInterval Interval;

        public readonly bool Powered => Remaining > 0;

        public ShipEnergy(double capacity, float chargeRate, float drainRate)
        {
            Capacity = Remaining = capacity;
            ChargeRate = chargeRate;
            DrainRate = drainRate;
            Sunlit = false;
            Interval = default;
        }

        internal void Advance(double start, double seconds, double arrival)
        {
            var rate = Sunlit ? ChargeRate : -DrainRate;
            var powered = rate < 0 ? math.min(seconds, Remaining / -rate) : seconds;
            Interval.WorkSeconds += math.max(0, powered - math.max(0, arrival - start));
            Interval.Blackout = powered > 0 ? seconds - powered : Interval.Blackout + seconds;
            Remaining = math.clamp(Remaining + rate * seconds, 0, Capacity);
        }
    }

    // Work uses powered time after arrival. Cell readiness still uses the shared simulation clock.
    internal struct PowerInterval
    {
        internal double WorkSeconds;
        internal double Blackout;
        internal bool StartedPowered;
        internal bool Sampled;

        internal PowerInterval(bool powered, double seconds = 0)
        {
            StartedPowered = powered;
            WorkSeconds = powered ? seconds : 0;
            Blackout = 0;
            Sampled = true;
        }
    }
}
