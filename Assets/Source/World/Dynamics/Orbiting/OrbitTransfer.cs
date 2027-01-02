using SpaceJunkyard.World.Saves;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Dynamics.Orbiting
{
    // The instantaneous orbit if the engines cut out now. Angles run from +Z towards +X.
    public readonly struct OrbitShape
    {
        private readonly double _axis;
        private readonly double _eccentricity;
        private readonly double _angle;

        public double Low => _axis * (1 - math.abs(_eccentricity));
        public double High => _axis * (1 + math.abs(_eccentricity));

        internal OrbitShape(double axis, double eccentricity = 0, double angle = 0)
        {
            _axis = axis;
            _eccentricity = eccentricity;
            _angle = angle;
        }

        internal OrbitShape(in SavedShape saved) : this(saved.Axis, saved.Eccentricity, saved.Angle)
        {
        }

        internal SavedShape Store()
        {
            return new SavedShape { Axis = _axis, Eccentricity = _eccentricity, Angle = _angle };
        }

        internal bool SamePath(OrbitShape other)
        {
            return _axis == other._axis && _eccentricity == other._eccentricity && _angle == other._angle;
        }

        internal float3 Point(double anomaly)
        {
            math.sincos(anomaly, out var sin, out var cos);
            math.sincos(_angle, out var x, out var z);
            var radial = _axis * (cos - _eccentricity);
            var tangent = _axis * math.sqrt(1 - _eccentricity * _eccentricity) * sin;
            return new float3((float)(x * radial + z * tangent), 0, (float)(z * radial - x * tangent));
        }
    }

    public struct OrbitTransfer : IComponentData
    {
        private const double Turn = 2 * math.PI_DBL;
        private const double PhaseTolerance = 1e-10;
        private double _halfBurn;
        private double _duration;
        private double _elapsed;
        private double _departure;
        private Orbiter _arrival;
        private double _axis;
        private double _eccentricity;
        private double _sweep;
        private double2 _impulses;
        private double _turnFrom;
        private double _trim;
        // Only between the energy check and the orbit advance in the same step.
        private double _coastTurnDelay;
        private bool _ignited;

        public bool Circularizing => _duration > 0 && _elapsed >= _duration - _halfBurn;
        readonly public double Remaining => _duration + _halfBurn - _elapsed;
        public bool Coasting => _elapsed < -_halfBurn;
        internal bool InDeparturePlace => Remaining <= 0 || Coasting;
        // Not the same as Coasting: a trip planned without preparation is at its first burn from the start.
        internal bool AwaitsIgnition => _duration > 0 && !_ignited;
        internal bool Committed => Remaining > 0 && !AwaitsIgnition;
        public bool Burning => !Coasting && (_elapsed < _halfBurn || Circularizing);
        public double UntilBurn => Coasting ? -_halfBurn - _elapsed : math.max(0, Remaining - 2 * _halfBurn);
        public OrbitShape Shape { get; private set; }
        public double Speed { get; private set; }
        public double BurnDeltaV { get; private set; }
        // Of the burn under way, whenever it began.
        internal double Impulse => Burning ? Push : 0;
        // Of the burn that is next or under way.
        readonly internal double Push => _elapsed < _halfBurn ? _impulses.x : _impulses.y;
        public double TotalDeltaV => math.csum(math.abs(_impulses));
        public double Heading { get; private set; }
        internal double Attitude => Heading + _trim;
        readonly internal double Trim => _trim;
        // Where the ship leaves its first orbit, had that burn taken no time. Arrival is the same for the second one.
        internal Orbiter Departure => new(_axis * (1 - _eccentricity), _departure);
        public Orbiter Arrival => _arrival;
        // When the ship would be at the point where Arrival is, had its second burn taken no time.
        internal double UntilArrival => _duration - _elapsed;
        internal bool Phasing => _sweep == Turn;

        // Speed, heading and shape are only worked out while time passes, so a paused game needs them from the save.
        internal OrbitTransfer(in SavedFlight saved)
        {
            this = default;
            _halfBurn = saved.HalfBurn;
            _duration = saved.Duration;
            _elapsed = saved.Elapsed;
            _departure = saved.Departure;
            _arrival = new Orbiter(saved.Arrival);
            _axis = saved.Axis;
            _eccentricity = saved.Eccentricity;
            _sweep = saved.Sweep;
            _impulses = new double2(saved.FirstImpulse, saved.SecondImpulse);
            _ignited = saved.Ignited;
            Shape = new OrbitShape(saved.Shape);
            Speed = saved.Speed;
            Heading = saved.Heading;
            _turnFrom = saved.TurnFrom;
            _trim = _duration > 0 ? TripTrim() : saved.TurnTrim;
        }

        internal readonly SavedFlight Store()
        {
            return new SavedFlight
            {
                HalfBurn = _halfBurn, Duration = _duration, Elapsed = _elapsed, Departure = _departure,
                Arrival = _arrival.Store(), Axis = _axis, Eccentricity = _eccentricity, Sweep = _sweep,
                FirstImpulse = _impulses.x, SecondImpulse = _impulses.y, Ignited = _ignited,
                Shape = Shape.Store(), Speed = Speed, Heading = Heading, TurnFrom = _turnFrom, TurnTrim = _trim
            };
        }

        internal static OrbitTransfer PlanWithTurn(Orbiter ship, Orbiter target, double mass, double burnSeconds,
            double preparation, double trim)
        {
            var plan = Plan(ship, target, mass, burnSeconds, preparation);
            if (plan.Remaining <= 0)
            {
                return new OrbitTransfer { Heading = ship.CurrentAngle, _trim = trim };
            }
            var seconds = ShipTurn.Seconds(trim, ShipTurn.ForImpulse(plan._impulses.x));
            if (seconds > plan.BurnWindows().x)
            {
                plan = Plan(ship, target, mass, burnSeconds, math.max(preparation, seconds));
            }
            plan._turnFrom = plan._trim = trim;
            return plan;
        }

        internal readonly OrbitTransfer StopWaiting()
        {
            return new OrbitTransfer { Heading = Heading, _trim = _trim };
        }

        // After ignition the energy for the remaining burn has already been set aside.
        internal bool StoppedByBattery(bool powered) => !powered && InDeparturePlace;

        internal readonly OrbitTransfer MissIgnition(double ignition)
        {
            return new OrbitTransfer
            {
                Heading = Heading, _trim = ShipTurn.ForImpulse(_impulses.x), _coastTurnDelay = ignition
            };
        }

        public static OrbitTransfer Plan(Orbiter ship, Orbiter target, double mass, double burnSeconds = 8,
            double preparation = 0)
        {
            preparation = math.max(0, preparation);
            var from = ship.Radius;
            var to = target.Radius;
            var phase = Wrap(target.CurrentAngle - ship.CurrentAngle);
            var axis = (from + to) / 2;
            double wait;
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
                // A pocket exactly one third ahead can round past the boundary after angle wrap.
                var ratio = (phase <= Turn / 3 + PhaseTolerance ? 1 : 2) - phase / Turn;
                duration = period * ratio;
                axis = to * math.pow(ratio, 2.0 / 3);
                sweep = Turn;
                wait = HalfBurn(burnSeconds, duration) + preparation;
            }
            else
            {
                var relativeSpeed = speed - Turn / period;
                var launchPhase = sweep - Turn * duration / period;
                // Find the next window whose ignition is still ahead, even near phase wrap.
                var earliest = HalfBurn(burnSeconds, duration) + preparation;
                var gap = phase - launchPhase - relativeSpeed * earliest;
                wait = earliest + Wrap(gap * math.sign(relativeSpeed)) / math.abs(relativeSpeed);
            }
            target.UpdateAngle(default, mass, wait + duration);
            var plan = new OrbitTransfer
            {
                _halfBurn = HalfBurn(burnSeconds, duration),
                _elapsed = -wait,
                Shape = new OrbitShape(from),
                Speed = ship.CircularSpeed(mass),
                Heading = ship.CurrentAngle,
                _duration = duration,
                _axis = axis,
                _eccentricity = 1 - from / axis,
                _departure = ship.CurrentAngle + speed * wait,
                _arrival = target,
                _sweep = sweep
            };
            plan._impulses = new double2(plan.FindImpulse(false, mass), plan.FindImpulse(true, mass));
            return plan;
        }

        // Only the fixed geometry and timing. Advancing a copy leaves this comparison true until cutoff.
        internal readonly bool SamePlan(in OrbitTransfer other)
        {
            return _duration == other._duration && _halfBurn == other._halfBurn && _departure == other._departure &&
                _axis == other._axis && _eccentricity == other._eccentricity && _sweep == other._sweep &&
                _arrival.Radius == other._arrival.Radius && _arrival.CurrentAngle == other._arrival.CurrentAngle;
        }

        // The change of speed within this step, whichever way it goes.
        internal readonly double DeltaVWithin(double delta)
        {
            if (_duration == 0 || delta <= 0)
            {
                return 0;
            }
            // Integrate the overlap with each powered arc, even when a step crosses both burns.
            if (_halfBurn == 0)
            {
                var departure = !_ignited && _elapsed + delta >= 0 ? math.abs(_impulses.x) : 0;
                return departure + (_elapsed + delta >= _duration ? math.abs(_impulses.y) : 0);
            }
            var elapsed = -BurnWindows().xz;
            var length = 2 * _halfBurn;
            var fraction = (math.clamp(elapsed + delta, 0, length) - math.clamp(elapsed, 0, length)) / length;
            return math.dot(math.abs(_impulses), fraction);
        }

        // Ignition and cutoff offsets from the start of this tick, for each powered arc.
        internal readonly double4 BurnWindows()
        {
            return new double4(-_halfBurn, _halfBurn, _duration - _halfBurn, _duration + _halfBurn) - _elapsed;
        }

        public void Advance(ref Orbiter ship, double mass, double delta)
        {
            BurnDeltaV = 0;
            if (delta <= 0 && _duration > 0)
            {
                return;
            }
            if (_duration == 0)
            {
                _trim = ShipTurn.Move(_trim, 0, delta - _coastTurnDelay);
                _coastTurnDelay = 0;
                Coast(ref ship, mass, delta);
                return;
            }

            var overrun = delta - Remaining;
            var wasCircularizing = Circularizing;
            _elapsed += delta;
            if (Coasting)
            {
                _trim = TripTrim();
                Coast(ref ship, mass, delta);
                return;
            }
            if (overrun >= 0 || Remaining <= 0)
            {
                var impulse = wasCircularizing ? 0 : _impulses.y;
                var coast = _halfBurn + math.max(0, overrun);
                var trim = ShipTurn.Move(ShipTurn.ForImpulse(_impulses.y), 0, overrun);
                ship = _arrival;
                this = default;
                BurnDeltaV = impulse;
                _trim = trim;
                Coast(ref ship, mass, coast);
                return;
            }

            if (!wasCircularizing && Circularizing)
            {
                BurnDeltaV = _impulses.y;
            }
            else if (!_ignited)
            {
                BurnDeltaV = _impulses.x;
            }
            _ignited = true;
            var state = Burning ? PoweredArc(mass, Circularizing) : Ellipse(_elapsed);
            var radius = math.length(state.Position);
            ship = new Orbiter(radius, _departure + math.atan2(state.Position.y, state.Position.x));
            Heading = _departure + math.atan2(-state.Velocity.x, state.Velocity.y);
            _trim = TripTrim();
            Speed = math.length(state.Velocity);
            Shape = Burning ? InstantOrbit(state, radius, mass) : new OrbitShape(_axis, _eccentricity, _departure);
        }

        private double TripTrim()
        {
            var departure = ShipTurn.ForImpulse(_impulses.x);
            var arrival = ShipTurn.ForImpulse(_impulses.y);
            if (Coasting)
            {
                // Aim with the local tangent so the last part of the turn follows the moving burn direction.
                return ShipTurn.Move(departure, _turnFrom, UntilBurn);
            }
            return _elapsed < _halfBurn ? departure : ShipTurn.Move(arrival, departure, UntilBurn);
        }

        private static double HalfBurn(double burnSeconds, double duration)
        {
            // The local cubic is accurate only for a short arc around each apsis. So a burn takes at most 4% of the trip,
            // and a very heavy ship with few boosters burns shorter than its weight asks for. It pays the same fuel.
            return math.clamp(burnSeconds * 0.5, 0, duration * 0.02);
        }

        private readonly double FindImpulse(bool arrival, double mass)
        {
            // Vis-viva in the same distance and time units as Orbiter.Period.
            var point = arrival ? _arrival : Departure;
            var circular = point.CircularSpeed(mass);
            var transfer = circular * math.sqrt(2 - point.Radius / _axis);
            return arrival ? circular - transfer : transfer - circular;
        }

        private void Coast(ref Orbiter ship, double mass, double delta)
        {
            ship.UpdateAngle(default, mass, delta);
            Heading = ship.CurrentAngle;
            Speed = ship.CircularSpeed(mass);
            Shape = new OrbitShape(ship.Radius);
        }

        private readonly OrbitShape InstantOrbit(State state, double radius, double mass)
        {
            var p = state.Position;
            var v = state.Velocity;
            var circular = _arrival.CircularSpeed(mass);
            var mu = circular * circular * _arrival.Radius;
            var h = p.x * v.y - p.y * v.x;
            var e = new double2(v.y, -v.x) * (h / mu) - p / radius;
            var axis = 1 / (2 / radius - math.lengthsq(v) / mu);
            return new OrbitShape(axis, math.length(e), _departure + math.atan2(e.y, e.x));
        }

        private readonly State PoweredArc(double mass, bool end)
        {
            var offset = end ? _halfBurn : -_halfBurn;
            var circle = end ? _arrival : Departure;
            var velocity = circle.CircularSpeed(mass);
            var angle = (end ? _sweep : 0) + offset * velocity / circle.Radius;
            math.sincos(angle, out var sin, out var cos);
            var circular = new State(new double2(cos, sin) * circle.Radius, new double2(-sin, cos) * velocity);
            var center = end ? _duration : 0;
            var transfer = Ellipse(center - offset);
            var seconds = _elapsed - center + _halfBurn;
            return State.Burn(end ? transfer : circular, end ? circular : transfer, seconds, 2 * _halfBurn);
        }

        private readonly State Ellipse(double time)
        {
            var mean = _sweep * time / _duration;
            var e = _eccentricity;
            var anomaly = mean;
            // Signed eccentricity places a descending burn at apoapsis.
            for (var i = 0; i < 7; i++)
            {
                anomaly -= (anomaly - e * math.sin(anomaly) - mean) / (1 - e * math.cos(anomaly));
            }
            math.sincos(anomaly, out var sin, out var cos);
            var minor = math.sqrt(1 - e * e);
            var rate = _sweep / (_duration * (1 - e * cos));
            return new State(_axis * new double2(cos - e, minor * sin), _axis * rate * new double2(-sin, minor * cos));
        }

        private readonly struct State
        {
            internal readonly double2 Position;
            internal readonly double2 Velocity;

            internal State(double2 position, double2 velocity)
            {
                Position = position;
                Velocity = velocity;
            }

            // Cubic Hermite approximation matches both position and velocity at ignition and cutoff.
            internal static State Burn(State start, State end, double seconds, double duration)
            {
                var u = seconds / duration;
                var displacement = end.Position - start.Position;
                var a = start.Velocity * duration;
                var b = 3 * displacement - 2 * a - end.Velocity * duration;
                var c = a + end.Velocity * duration - 2 * displacement;
                return new State(start.Position + u * (a + u * (b + u * c)),
                    (a + u * (2 * b + 3 * u * c)) / duration);
            }
        }

        private static double Wrap(double angle)
        {
            return angle - Turn * math.floor(angle / Turn);
        }
    }
}
