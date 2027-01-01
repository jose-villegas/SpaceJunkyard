using System;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Flight
{
    internal enum TripPhase
    {
        None, Waiting, Burn, Coast, SecondBurn, Arrived, Lost
    }

    internal enum TripGoal
    {
        Pocket, Depot, Buyer
    }

    // The destination is the live pocket or berth, left empty if the anchor is unavailable.
    internal struct TripSnapshot
    {
        internal Entity Ship;
        internal Entity Body;
        internal double Mass;
        internal Orbiter Orbit;
        internal OrbitTransfer Flight;
        internal Entity Anchor;
        internal Entity TargetBody;
        internal TripGoal Goal;
        internal Orbiter Destination;
        // How far its debris, or the station beside the berth, reaches from there.
        internal float Reach;
        // Nobody flies it. It is planned anew in every frame, always from now. Its paths are kept: see TripPrediction.StillFits.
        internal bool Previewed;

        internal readonly TripPhase Phase()
        {
            if (Anchor == Entity.Null && Flight.Remaining <= 0)
            {
                return TripPhase.None;
            }
            if (Anchor == Entity.Null || Body == Entity.Null || Body != TargetBody ||
                !(Mass > 0) || !(Destination.Radius > 0) || !(Orbit.Radius > 0))
            {
                return TripPhase.Lost;
            }
            if (Flight.Remaining <= 0)
            {
                return StationBerth.InFormation(Orbit, Destination) ? TripPhase.Arrived : TripPhase.Lost;
            }
            // A station can still be there but its berth may no longer be the one we set out for.
            var atMeeting = Destination;
            atMeeting.UpdateAngle(default, Mass, Flight.UntilArrival);
            if (!StationBerth.InFormation(Flight.Arrival, atMeeting))
            {
                return TripPhase.Lost;
            }
            if (Flight.Coasting)
            {
                return TripPhase.Waiting;
            }
            if (Flight.Circularizing)
            {
                return TripPhase.SecondBurn;
            }
            return Flight.Burning ? TripPhase.Burn : TripPhase.Coast;
        }

        internal readonly TripPoint ShipAfter(double seconds, out double heading)
        {
            var orbit = Orbit;
            var flight = Flight;
            flight.Advance(ref orbit, Mass, seconds);
            heading = flight.Heading;
            return new TripPoint(Body, orbit, Flight.UntilArrival - seconds);
        }

        internal readonly TripPoint TargetAfter(double seconds, out double heading)
        {
            var orbit = Destination;
            orbit.UpdateAngle(default, Mass, seconds);
            heading = orbit.CurrentAngle;
            return new TripPoint(TargetBody, orbit, Flight.UntilArrival - seconds);
        }
    }

    internal readonly struct TripPoint
    {
        internal readonly Entity Body;
        internal readonly float3 Local;
        internal readonly double UntilMeeting;

        internal TripPoint(Entity body, Orbiter orbit, double untilMeeting)
        {
            Body = body;
            Local = orbit.CalculateCurrentEllipticalPosition(default);
            UntilMeeting = untilMeeting;
        }

        private TripPoint(Entity body, float3 local, double untilMeeting)
        {
            Body = body;
            Local = local;
            UntilMeeting = untilMeeting;
        }

        // Around the body, by an angle given as its sine and cosine.
        internal TripPoint Turned(float2 turn)
        {
            return new TripPoint(Body, new float3(Local.x * turn.y + Local.z * turn.x, Local.y, Local.z * turn.y - Local.x * turn.x),
                UntilMeeting);
        }
    }

    // Read from the meeting back to the live end. If more than a lap remains, draw on round to
    // close the circle once. Inserting the live point avoids a chord from the old lap to the new one.
    internal sealed class TripPath
    {
        private const int Segments = 254;
        private const int Waiting = 96;
        private const int DepartureBurn = 5;
        private const int ArrivalHalfBurn = 3;
        private const int Transfer = Segments - Waiting - DepartureBurn - ArrivalHalfBurn;
        private readonly TripPoint[] _samples = new TripPoint[Segments + 1];
        private int _length;
        private double _loopStart;
        private double _period;
        private TripPoint _live;
        private float2 _turn;

        internal int LiveIndex { get; private set; }
        internal int Count { get; private set; }
        internal float Reach { get; private set; }
        internal TripPoint this[int index] =>
            index == LiveIndex ? _live : _samples[index < LiveIndex ? index : index - 1].Turned(_turn);

        internal void Clear()
        {
            Count = LiveIndex = _length = 0;
            Reach = 0;
            Turn(0);
        }

        // From how it was traced.
        internal void Turn(double angle)
        {
            math.sincos(angle, out var sin, out var cos);
            _turn = new float2((float)sin, (float)cos);
        }

        internal void Trace(in TripSnapshot trip, bool ship)
        {
            Clear();
            var flight = trip.Flight;
            var until = flight.UntilArrival;
            _samples[_length++] = new TripPoint(trip.TargetBody, flight.Arrival, 0);
            var wait = ship && flight.Coasting ? flight.UntilBurn : 0;
            _period = (ship ? trip.Orbit : trip.Destination).Period(trip.Mass);
            _loopStart = ship ? until - wait : 0;
            if (ship)
            {
                // Include burn boundaries even when the wait spans many revolutions.
                var windows = flight.BurnWindows();
                Arc(trip, true, math.max(0, windows.z), ArrivalHalfBurn);
                Arc(trip, true, math.max(0, windows.y), Transfer);
                Arc(trip, true, wait, DepartureBurn);
            }
            var circular = ship ? wait : until;
            if (circular > 0)
            {
                Arc(trip, ship, math.max(0, circular - _period), ship ? Waiting : Segments);
            }
            LiveIndex = _length;
            for (var i = 0; i < _length; i++)
            {
                Reach = math.max(Reach, math.length(_samples[i].Local));
            }
        }

        internal void Trim(TripPoint live)
        {
            _live = live;
            var time = live.UntilMeeting;
            var full = time - _loopStart >= _period;
            if (full)
            {
                time = _loopStart + (time - _loopStart) % _period;
            }
            while (LiveIndex > 1 && _samples[LiveIndex - 1].UntilMeeting >= time)
            {
                LiveIndex--;
            }
            while (LiveIndex < _length && _samples[LiveIndex].UntilMeeting < time)
            {
                LiveIndex++;
            }
            Count = (full ? _length : LiveIndex) + 1;
        }

        private void Arc(in TripSnapshot trip, bool ship, double end, int steps)
        {
            var start = trip.Flight.UntilArrival - _samples[_length - 1].UntilMeeting;
            if (start <= end)
            {
                return;
            }
            for (var i = 1; i <= steps; i++)
            {
                var seconds = math.lerp(start, end, (double)i / steps);
                _samples[_length++] = ship ? trip.ShipAfter(seconds, out _) : trip.TargetAfter(seconds, out _);
            }
        }
    }

    internal sealed class TripPrediction
    {
        // How far a kept path may be off, in seconds and in radians. Nobody sees either.
        private const double Late = 0.02;
        private const double Aside = 1e-4;
        // Of the time until they meet: where both chevrons are.
        private const double Ahead = 0.23;
        private TripSnapshot _last;
        private OrbitTransfer _traced;

        internal TripPath ShipPath { get; } = new();
        internal TripPath TargetPath { get; } = new();
        internal TripPhase Phase { get; private set; }
        internal TripGoal Goal => _last.Goal;
        internal Entity Anchor => _last.Anchor;
        internal bool Previewed => _last.Previewed;
        internal LabelSign TargetSign => Goal switch
        {
            TripGoal.Depot => LabelSign.Fuel,
            TripGoal.Buyer => LabelSign.Coins,
            _ => LabelSign.Magnet
        };
        internal bool Active => Phase != TripPhase.None && Phase != TripPhase.Lost;
        internal bool Approaching => UntilMeeting > 0;
        internal float TargetReach => _last.Reach;
        internal double TargetRadius => Active ? _last.Destination.Radius : 0;
        // Once braking starts the live apoapsis takes over from the full transfer ellipse.
        internal double PlannedReach => Phase == TripPhase.SecondBurn ? TargetRadius : math.max(TargetRadius, ShipPath.Reach);
        // A replacement may already be in either burn this frame.
        internal bool Changed { get; private set; }
        internal int Revision { get; private set; }
        internal TripPoint Ship { get; private set; }
        internal TripPoint Target { get; private set; }
        internal TripPoint Meeting { get; private set; }
        // The place of the first burn.
        internal float3 Departure { get; private set; }
        // The ring goes at the middle of the burn, on the map as in space.
        internal bool BeforeDeparture { get; private set; }
        // It turns once around the planet and meets where it left.
        internal bool OneOrbit => _last.Flight.Phasing;
        internal TripPoint ShipMark { get; private set; }
        internal TripPoint TargetMark { get; private set; }
        internal double ShipHeading { get; private set; }
        internal double TargetHeading { get; private set; }
        internal double UntilBurn { get; private set; }
        internal double UntilMeeting { get; private set; }
        internal double ToCutoff { get; private set; }
        // Until the engines start for the second time, as every clock counts to an ignition.
        internal int MeetingSeconds { get; private set; }
        internal int BurnSeconds { get; private set; }
        internal bool FastClock { get; private set; }

        internal void Update(in TripSnapshot trip, int speed = 1)
        {
            var phase = trip.Phase();
            Changed = Replaced(trip, phase);
            FastClock = speed * UiMotion.Middle >= 1;
            if (!Changed && Phase == phase && trip.Flight.Remaining == _last.Flight.Remaining &&
                trip.Orbit.CurrentAngle == _last.Orbit.CurrentAngle && trip.Orbit.Radius == _last.Orbit.Radius &&
                trip.Destination.CurrentAngle == _last.Destination.CurrentAngle)
            {
                return;
            }
            Revision++;
            Phase = phase;
            _last = trip;
            var flight = trip.Flight;
            UntilMeeting = Active ? math.max(0, flight.UntilArrival) : 0;
            UntilBurn = phase == TripPhase.Waiting ? flight.UntilBurn : 0;
            var windows = flight.BurnWindows();
            BeforeDeparture = UntilMeeting > 0 && (windows.x + windows.y) / 2 > MeetingRing.LeaveLead;
            ToCutoff = phase == TripPhase.SecondBurn ? flight.Remaining : phase == TripPhase.Burn ? windows.y : 0;
            MeetingSeconds = UntilMeeting > 0 ? (int)math.ceil(math.max(0, windows.z)) : 0;
            BurnSeconds = (int)math.ceil(UntilBurn > 0 ? UntilBurn : ToCutoff);
            Ship = new TripPoint(trip.Body, trip.Orbit, UntilMeeting);
            Target = Active ? new TripPoint(trip.TargetBody, trip.Destination, UntilMeeting) : default;
            if (UntilMeeting <= 0)
            {
                ShipPath.Clear();
                TargetPath.Clear();
                Meeting = ShipMark = TargetMark = default;
                Departure = default;
                ShipHeading = TargetHeading = 0;
                return;
            }
            if (Changed || ShipPath.Count == 0 || trip.Previewed && !StillFits(flight))
            {
                _traced = flight;
                ShipPath.Trace(trip, true);
                TargetPath.Trace(trip, false);
            }
            ShipPath.Trim(Ship);
            TargetPath.Trim(Target);
            Meeting = ShipPath[0];
            Departure = flight.Departure.CalculateCurrentEllipticalPosition(default);
            // Both chevrons refer to the same future instant.
            var ahead = UntilMeeting * Ahead;
            ShipMark = trip.ShipAfter(ahead, out var shipHeading);
            TargetMark = trip.TargetAfter(ahead, out var targetHeading);
            ShipHeading = shipHeading;
            TargetHeading = targetHeading;
        }

        // A way that is only looked at always starts now. On one ring it takes the same time from everywhere, so all of it turns
        // with the ship. Between two rings the ship waits for one and the same window, so it stays where it is and gets shorter.
        private bool StillFits(in OrbitTransfer flight)
        {
            var turn = Math.IEEERemainder(flight.Arrival.CurrentAngle - _traced.Arrival.CurrentAngle, 2 * math.PI_DBL);
            if (math.abs(flight.UntilArrival - _traced.UntilArrival) > Late)
            {
                if (math.abs(turn) > Aside)
                {
                    return false;
                }
                turn = 0;
            }
            ShipPath.Turn(turn);
            TargetPath.Turn(turn);
            return true;
        }

        private bool Replaced(in TripSnapshot trip, TripPhase phase)
        {
            if (trip.Ship != _last.Ship || trip.Body != _last.Body || trip.Mass != _last.Mass ||
                trip.Anchor != _last.Anchor || trip.TargetBody != _last.TargetBody || trip.Goal != _last.Goal ||
                trip.Previewed != _last.Previewed || !trip.Destination.SameOrigin(_last.Destination) ||
                (phase == TripPhase.Lost) != (Phase == TripPhase.Lost))
            {
                return true;
            }
            if (trip.Previewed)
            {
                return trip.Orbit.Radius != _last.Orbit.Radius;
            }
            if (trip.Flight.Remaining <= 0)
            {
                return phase == TripPhase.None && trip.Orbit.Radius != _last.Orbit.Radius;
            }
            return trip.Flight.Remaining > _last.Flight.Remaining || !trip.Flight.SamePlan(_last.Flight);
        }
    }
}
