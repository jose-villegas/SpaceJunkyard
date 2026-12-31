using SpaceJunkyard.World.Saves;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // Circular coast, or the instantaneous polar position supplied by an active transfer.
    public struct Orbiter : IComponentData
    {
        private readonly double _radius;
        private readonly double _initialAngle;
        private double _currentAngle;
        private double _currentTime;

        public double CurrentAngle
        {
            get => _currentAngle;
            set => _currentAngle = (value % (2f * Constants.PI));
        }

        public double Radius => _radius;
        public bool AlignToOrbit { get; }

        public double Time => _currentTime;

        public Orbiter(double radius, double angle = 0, bool alignToOrbit = false)
        {
            _initialAngle = _currentAngle = angle;
            _radius = radius;
            _currentTime = 0;
            AlignToOrbit = alignToOrbit;
        }

        internal Orbiter(in SavedOrbit saved) : this(saved.Radius, saved.Start)
        {
            _currentAngle = saved.Angle;
            _currentTime = saved.Time;
        }

        internal readonly SavedOrbit Store()
        {
            return new SavedOrbit { Radius = _radius, Start = _initialAngle, Angle = _currentAngle, Time = _currentTime };
        }

        // An offset such as a berth changes the starting angle. Ordinary motion leaves it alone.
        internal readonly bool SameOrigin(in Orbiter other)
        {
            return _radius == other._radius && _initialAngle == other._initialAngle;
        }

        // The same orbit after this many seconds of its own time.
        internal readonly Orbiter At(double time, double mass)
        {
            var orbit = this;
            orbit._currentTime = time;
            orbit.UpdateAngle(default, mass, 0);
            return orbit;
        }

        public readonly float3 CalculateCurrentEllipticalPosition(float3 center)
        {
            return new float3((float) (center.x + _radius * math.sin(_currentAngle)), center.y,
                (float) (center.z + _radius * math.cos(_currentAngle)));
        }

        public float3 UpdateAngle(float3 center, double mass, double deltaTime)
        {
            var period = Period(mass);
            _currentTime = (_currentTime + deltaTime) % period;
            CurrentAngle = _initialAngle + math.lerp(0.0, 2.0 * Constants.PI, _currentTime / period);

            return CalculateCurrentEllipticalPosition(center);
        }

        public readonly double Period(double mass)
        {
            var radiusAU = _radius * Constants.GAME_AU_UNIT;
            // reduction of period formula from kepler's third law using AU as distance
            return math.sqrt(math.pow(radiusAU, 3) / mass);
        }

        public readonly double CircularSpeed(double mass)
        {
            return 2 * math.PI_DBL * _radius / Period(mass);
        }

        internal readonly Orbiter Offset(double angle)
        {
            return new Orbiter(_radius, _initialAngle + angle)
            {
                _currentTime = _currentTime,
                CurrentAngle = _currentAngle + angle
            };
        }

        // In a straight line, for two orbits around the same body.
        internal readonly double Distance(Orbiter other)
        {
            var apart = _radius * _radius + other._radius * other._radius -
                2 * _radius * other._radius * math.cos(_currentAngle - other._currentAngle);
            return math.sqrt(math.max(0, apart));
        }

        public readonly double TimeForAngle(double mass, double angle = 0)
        {
            var period = Period(mass);
            var t = angle / (2.0 * Constants.PI);
            return t * period;
        }
    }
}
