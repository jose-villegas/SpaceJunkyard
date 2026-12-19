using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // Two impulsive burns in the common orbital plane. Angles increase from +Z towards +X.
    public struct OrbitTransfer : IComponentData
    {
        private const double Turn = 2 * math.PI_DBL;
        private double _wait;
        private double _duration;
        private double _elapsed;
        private double _departure;
        private double _arrivalRadius;
        private double _axis;
        private double _eccentricity;
        private double _sweep;

        public float TimeScale;
        public double Remaining => _wait + (_duration - _elapsed);
        public bool Coasting => _wait > 0;
        public double Heading { get; private set; }
        public Orbiter Arrival => new Orbiter(_arrivalRadius, _departure + _sweep);

        public static OrbitTransfer Plan(Orbiter ship, Orbiter target, double mass)
        {
            var from = ship.Radius;
            var to = target.Radius;
            var phase = Wrap(target.CurrentAngle - ship.CurrentAngle);
            var axis = (from + to) / 2;
            var wait = 0.0;
            var sweep = math.PI_DBL;
            var period = target.Period(mass);
            var duration = new Orbiter(axis).Period(mass) / 2;
            var speed = Turn / ship.Period(mass);
            if (math.abs(from - to) < 1e-6)
            {
                if (math.min(phase, Turn - phase) < 1e-7)
                {
                    return default;
                }

                // Equal periods cannot close a phase gap. Return to this point in one revolution.
                // For large leads take the outer route to avoid a low periapsis.
                var ratio = (phase <= Turn / 3 ? 1 : 2) - phase / Turn;
                duration = period * ratio;
                axis = to * math.pow(ratio, 2.0 / 3);
                sweep = Turn;
            }
            else
            {
                var relativeSpeed = speed - Turn / period;
                var launchPhase = sweep - Turn * duration / period;
                wait = Wrap((phase - launchPhase) * math.sign(relativeSpeed)) / math.abs(relativeSpeed);
            }

            return new OrbitTransfer
            {
                _wait = wait,
                _duration = duration,
                _axis = axis,
                _eccentricity = 1 - from / axis,
                _departure = ship.CurrentAngle + speed * wait,
                _arrivalRadius = to,
                _sweep = sweep
            };
        }

        public void Advance(ref Orbiter ship, double mass, double delta)
        {
            if (delta < _wait || Remaining == 0)
            {
                _wait = math.max(0, _wait - delta);
                ship.UpdateAngle(float3.zero, mass, delta);
                Heading = ship.CurrentAngle;
                return;
            }

            delta -= _wait;
            _wait = 0;
            var left = _duration - _elapsed;
            if (delta >= left)
            {
                _elapsed = _duration;
                ship = Arrival;
                ship.UpdateAngle(float3.zero, mass, delta - left);
                Heading = ship.CurrentAngle;
                return;
            }

            _elapsed += delta;
            var mean = _sweep * _elapsed / _duration;
            var e = _eccentricity;
            var anomaly = mean;
            // Signed eccentricity places a descending burn at apoapsis.
            for (var i = 0; i < 7; i++)
            {
                anomaly -= (anomaly - e * math.sin(anomaly) - mean) / (1 - e * math.cos(anomaly));
            }
            math.sincos(anomaly, out var sin, out var cos);
            ship = Position(sin, cos, out var minor);
            Heading = _departure + math.atan2(sin, minor * cos);
        }

        public readonly Orbiter AtEccentricAnomaly(double anomaly)
        {
            math.sincos(anomaly, out var sin, out var cos);
            return Position(sin, cos, out _);
        }

        internal readonly bool SamePath(in OrbitTransfer other)
        {
            return _axis == other._axis && _eccentricity == other._eccentricity &&
                _departure == other._departure && _sweep == other._sweep;
        }

        private readonly Orbiter Position(double sin, double cos, out double minor)
        {
            var e = _eccentricity;
            minor = math.sqrt(1 - e * e);
            return new Orbiter(_axis * (1 - e * cos), _departure + math.atan2(minor * sin, cos - e));
        }

        private static double Wrap(double angle)
        {
            return angle - Turn * math.floor(angle / Turn);
        }
    }
}
