using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using FlightStage = SpaceJunkyard.World.Dynamics.Orbiting.FlightStage;
using V2 = System.Numerics.Vector2;
using V3 = System.Numerics.Vector3;

namespace SpaceJunkyard.Presentation.Flight
{
    // The flight camera has just moved. Project from the centre of the current leg, in panel points.
    internal sealed class SpaceMarks : IDisposable
    {
        internal struct BurnLabel
        {
            // How far it has gone over from its ring to the ship.
            internal float Aboard;
            // Where it stood until the engines started.
            internal float3 From;
            // Of the arrow.
            internal float Side;
            // How near the corners of the target are.
            internal float Corners;
        }

        private const int Target = 0;
        // At the second ring. It becomes the flame of that burn.
        private const int Clock = 1;
        private const int Burn = 2;
        private const int Low = 3;
        private const int High = 4;
        private const int Capacity = 5;
        private const int MostLabels = 4;
        private const float TargetRadius = 14;
        // At their diagonal the corners reach this much farther out, and a little more.
        private const float PastCorners = 1.5f;
        // Just beyond where the camera begins to see.
        private const float PastNear = 1.1f;
        private const float SmallestJoinedRadius = 12;
        private const float JoinedClearance = 4;
        private const float LeastClearance = 6;
        private const float LeastSquare = 0.001f;
        private const float DirectionSize = 14;
        private const float ChevronSize = 4;
        private const float ChevronsApart = 16;
        private const string DepartureName = "Departure";
        private const string MeetingName = "Rendezvous";
        // Between the end of a line and what it points to.
        private const float LineGap = 3;
        // Of a wish for a side, as strong as any. See LabelSeats.
        private const float SideWish = 40;
        // A short step along a push, to see which way it goes in the view.
        private const float LittleWay = 0.01f;
        // Beside the panels, what else on the screen has clay of its own.
        private static readonly string[] OtherClay = { "refusal", ShipFrame.HeadName };
        private readonly VisualElement _space;
        private readonly SafeArea _area;
        private readonly VisualElement[] _panels;
        private readonly LabelBox[] _occupied;
        // And the rings that the flame has left for the ship.
        private readonly LabelBox[] _ship = new LabelBox[3];
        private readonly List<float4> _stations = new(12);
        private readonly FloatingLabel[] _labels = new FloatingLabel[Capacity];
        private readonly LabelSeats _places = new(Capacity);
        private readonly TargetCorners _corners;
        private readonly MeetingRing _first, _second;
        private readonly SpaceMark _low, _high;
        private readonly LabelCandidate[] _candidates = new LabelCandidate[Capacity];
        private readonly LabelSeat[] _seats = new LabelSeat[Capacity];
        private readonly LabelPresence[] _presence = new LabelPresence[Capacity];
        // Seen from the planet, and from the camera. Also of a label that fades, whose place moves on in the view.
        private readonly float3[] _spots = new float3[Capacity];
        private readonly Vector3[] _points = new Vector3[Capacity];
        private readonly int[] _columns = new int[Capacity];
        private readonly BurnLabel[] _burns = new BurnLabel[Capacity];
        private readonly SalvageHudSystem _bridge;
        private readonly Camera _camera;
        private readonly MeetingClock _clock;
        private (V3, float)[] _balls = new (V3, float)[4];
        private V3 _center;
        private LabelBox _sky;
        private V2 _middle;
        private float _shipRadius;
        private int _sample = -1;
        private double _time;
        private OrbitColors _colors;
        private string _separator;
        private Quaternion _turn;
        private int _count;
        private int _blocked;
        private int _shown;
        private int _inWay;
        private bool _drawn;
        private bool _revealing;
        private bool _gliding;
        private LabelPresence _cornerPresence;
        private LabelPresence _arrowPresence;
        private LabelPointer _arrow;
        private Vector2 _target;
        private Vector2 _vessel;
        private float _radius;
        private float _focal;
        private float _clearance;
        private bool _visible;
        private bool _pair;
        private Vector2 _here;
        private Vector2 _there;
        private Vector2 _shipWay;
        private Vector2 _targetWay;
        private bool _hereCovered;
        private bool _thereCovered;
        private LabelBeat _beat;

        internal ReadOnlySpan<VisualElement> Panels => _panels;

        internal SpaceMarks(VisualElement root, VisualElement[] others, Camera camera, SalvageHudSystem bridge,
            MeetingClock clock, Material marks)
        {
            _clock = clock;
            _bridge = bridge;
            _camera = camera;
            _space = root.Q("space");
            _corners = new TargetCorners(_space, camera.transform, marks);
            _first = new MeetingRing(DepartureName, _space, camera.transform, marks);
            _second = new MeetingRing(MeetingName, _space, camera.transform, marks);
            _low = new SpaceMark("Periapsis", _space, camera.transform, marks, 5);
            _high = new SpaceMark("Apoapsis", _space, camera.transform, marks, 5);
            _area = root.Q<SafeArea>();
            var panels = root.Query(className: "panel").ToList();
            foreach (var name in OtherClay)
            {
                if (root.Q(name) is { } other)
                {
                    panels.Add(other);
                }
            }
            foreach (var screen in others)
            {
                panels.AddRange(screen.Query(className: "panel").ToList());
            }
            _panels = panels.ToArray();
            _occupied = new LabelBox[_panels.Length];
            for (var i = 0; i < Capacity; i++)
            {
                // Keep depth independent of the short turn that reveals the entire face.
                var place = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                place.AddToClassList("orbit-place");
                _space.Add(place);
                _labels[i] = new FloatingLabel(place, $"orbit-sign-{i}");
            }
            _space.generateVisualContent += Draw;
        }

        public void Dispose()
        {
            _space.generateVisualContent -= Draw;
            _corners.Dispose();
            _first.Dispose();
            _second.Dispose();
            _low.Dispose();
            _high.Dispose();
            foreach (var label in _labels)
            {
                var place = label.parent;
                label.Dispose();
                place.RemoveFromHierarchy();
            }
        }

        internal void Offer(ref LabelHit hit)
        {
            for (var key = 0; key < Capacity; key++)
            {
                if ((_shown & (1 << key)) != 0)
                {
                    hit.Offer(_labels[key], false, _presence[key].Amount * _seats[key].Opacity > 0);
                }
            }
            var corners = TargetInk(false);
            if ((_shown & (1 << Target)) != 0 && _visible && !_places.Pointer.HasValue && corners > 0)
            {
                var radius = _radius * LabelPresence.Size(corners, UiMotion.Reduced);
                hit.Corners(_space, _space.LocalToWorld(_target), radius, _bridge.Trip.TargetSign, false,
                    (_space.LocalToWorld(_vessel), _clearance));
            }
        }

        internal void Highlight(LabelBeat beat)
        {
            if (_beat.Same(beat))
            {
                return;
            }
            _low.Grow(beat.Scale(LabelSign.Pe));
            _high.Grow(beat.Scale(LabelSign.Ap));
            _corners.Grow(beat.Scale(_bridge.Trip.TargetSign));
            var atShip = beat.AtShip(_bridge.Trip.ToCutoff);
            _labels[Burn].BurnMark(_bridge.Trip.Phase == TripPhase.Burn ? atShip : 1);
            _labels[Clock].BurnMark(_bridge.Trip.Phase == TripPhase.SecondBurn ? atShip : 1);
            _beat = beat;
            _space.MarkDirtyRepaint();
        }

        internal void Project(Vector3 centerFromCamera, float seconds)
        {
            var trip = _bridge.Trip;
            if (_space.panel == null)
            {
                return;
            }
            if (_bridge.Colors == null || !(_space.layout.height > 0))
            {
                Clear();
                _first.Clear();
                _second.Clear();
                return;
            }
            // Also when the trip is gone, as they need a moment to go.
            MoveRings(centerFromCamera, seconds);
            if (!trip.Active)
            {
                Clear();
                return;
            }
            if (!ViewChanged(centerFromCamera))
            {
                return;
            }
            if (trip.Changed)
            {
                _places.Reset();
                Array.Clear(_columns, 0, _columns.Length);
                Array.Clear(_burns, 0, _burns.Length);
            }
            var view = View();
            var snap = !_drawn || trip.Changed;
            _drawn = true;
            var opening = _corners.OpenUp(trip.Phase == TripPhase.Arrived, seconds, snap);
            Candidates(view, trip, seconds);
            var seats = _places.Place(view, _candidates.AsSpan(0, _count), MostLabels, _time += seconds,
                _pair ? (Pair(_here), Pair(_there)) : null, seconds);
            if (_pair && (!ClearOfLabels(_places.Goals, _here) || !ClearOfLabels(_places.Goals, _there) || NearStation(view)))
            {
                _pair = false;
            }
            Show(view, seats, seconds, snap);
            ShowTarget(seconds, snap);
            _revealing |= opening;
            PlaceMarks(view, seconds, snap);
            _space.MarkDirtyRepaint();
        }

        private void MoveRings(Vector3 centerFromCamera, float seconds)
        {
            var trip = _bridge.Trip;
            // Of the ship itself. The trip can be one that is only looked at.
            var flight = _bridge.Flight;
            var soon = flight.Stage != FlightStage.Orbit && flight.UntilPreparing <= MeetingRing.OpenLead * _bridge.Speed;
            var burning = flight.Stage is FlightStage.Departure or FlightStage.Arrival;
            var goal = new MeetingRing.Goal
            {
                Ship = _bridge.Selected, Changed = trip.Changed, Push = (float)flight.Push, Passed = Passed(FlightStage.Departure),
                Left = burning ? 0 : (float)flight.Seconds / _bridge.Speed, Open = soon, Place = trip.Departure
            };
            goal.Shown = trip.Approaching && !goal.Passed;
            var turn = Quaternion.Inverse(_camera.transform.rotation);
            Move(_first, goal, LabelSign.Flame);
            // Never both open at once. A trip on one orbit even burns twice at the same place.
            goal.Open = soon && flight.Stage > FlightStage.Departure && !_first.Visible;
            goal.Passed = Passed(FlightStage.Arrival);
            goal.Shown = trip.Approaching && !goal.Passed && !(_first.Visible && trip.OneOrbit);
            goal.Place = trip.Meeting.Local;
            Move(_second, goal, _second.Opening ? LabelSign.Flame : LabelSign.Timer);

            void Move(MeetingRing ring, in MeetingRing.Goal goal, LabelSign sign)
            {
                var focal = Focal();
                ring.Follow(goal, focal / Mathf.Max(LeastSquare, Seen(goal.Place).z), seconds);
                ring.Show(Seen(ring.Place), turn, focal, _beat.Scale(sign), _bridge.Colors.BeadTip, _bridge.Colors.Flame);
            }

            Vector3 Seen(float3 local) => turn * (centerFromCamera + (Vector3)local);
        }

        // A long step can skip the middle of a burn, or all that was left of the trip.
        private bool Passed(FlightStage burn)
        {
            var flight = _bridge.Flight;
            return _bridge.Trip.Phase == TripPhase.Arrived || flight.Stage > burn ||
                flight.Stage == burn && flight.UntilMiddle <= MeetingRing.LeaveLead;
        }

        private float Focal() => _space.layout.height / (2 * Mathf.Tan(0.5f * _camera.fieldOfView * Mathf.Deg2Rad));

        private bool NearStation(LabelView view)
        {
            foreach (var station in _stations)
            {
                var center = Local(station.xyz);
                if (view.Covers(center, station.w, Pair(_here), 9) || view.Covers(center, station.w, Pair(_there), 9))
                {
                    return true;
                }
            }
            return false;
        }

        private bool ViewChanged(Vector3 centerFromCamera)
        {
            var turn = Quaternion.Inverse(_camera.transform.rotation);
            var moved = !_turn.Equals(turn);
            _turn = turn;
            var center = CameraPoint(centerFromCamera);
            var focal = Focal();
            var middle = Pair(_space.contentRect.center);
            var sky = Box(_area);
            var separator = LocalizerHost.Current?.Language.Culture.NumberFormat.NumberDecimalSeparator ?? ".";
            var panels = PanelsChanged();
            var stations = OrbitExposure.Remember(_bridge.Stations, _stations);
            if (!moved && !panels && !stations && !Moving() &&
                _sample == _bridge.Exposure.SampleRevision &&
                _center == center && _middle == middle && _focal == focal && _sky.Same(sky) &&
                _shipRadius == _bridge.ShipRadius && _colors == _bridge.Colors && _separator == separator)
            {
                return false;
            }
            (_center, _middle, _focal, _sky) = (center, middle, focal, sky);
            _sample = _bridge.Exposure.SampleRevision;
            _shipRadius = _bridge.ShipRadius;
            _colors = _bridge.Colors;
            _separator = separator;
            return true;
        }

        private bool Moving() => _places.Moving || _revealing || _gliding || _first.Moving || _second.Moving;

        private LabelView View()
        {
            var ship = Local(_bridge.Trip.Ship.Local);
            var position = _middle + new V2(ship.X, ship.Y) * (_focal / Mathf.Max(0.001f, ship.Z));
            _vessel = Point(position);
            // The outline of the ball around the ship, as in FlightView.Near.
            var past = Mathf.Max(LeastSquare, ship.Z * ship.Z - _shipRadius * _shipRadius);
            _clearance = Mathf.Max(LeastClearance, _shipRadius * _focal / Mathf.Sqrt(past));
            _ship[0] = new LabelBox(position, new V2(_clearance * 2));
            _inWay = 1;
            LeftBehind(Burn, _first);
            LeftBehind(Clock, _second);
            var bodies = _bridge.Exposure.Bodies;
            if (bodies.Count > _balls.Length)
            {
                Array.Resize(ref _balls, bodies.Count);
            }
            for (var i = 0; i < bodies.Count; i++)
            {
                _balls[i] = (Local(bodies[i].xyz), bodies[i].w);
            }
            return new LabelView(_sky, _middle, _focal, Mathf.Max(_center.Z, 0.001f),
                _occupied.AsSpan(0, _blocked), _ship.AsSpan(0, _inWay), _balls.AsSpan(0, bodies.Count));
        }

        // No label names it any more, and still none should cover it.
        private void LeftBehind(int key, MeetingRing ring)
        {
            var place = Local(ring.Place);
            if (_burns[key].Aboard > 0 && ring.Visible && place.Z > 0)
            {
                _ship[_inWay++] = new LabelBox(_middle + new V2(place.X, place.Y) * (_focal / place.Z), new V2(2 * MeetingRing.Edge));
            }
        }

        private bool PanelsChanged()
        {
            var count = 0;
            var changed = false;
            foreach (var panel in _panels)
            {
                if (panel.panel != null && panel.resolvedStyle.display != DisplayStyle.None && panel.layout.width > 0)
                {
                    var box = Box(panel);
                    changed |= !_occupied[count].Same(box);
                    _occupied[count++] = box;
                }
            }
            changed |= count != _blocked;
            _blocked = count;
            return changed;
        }

        private LabelBox Box(VisualElement element)
        {
            var rect = element.worldBound;
            return new LabelBox(Pair(_space.WorldToLocal(rect.center)), Pair(rect.size));
        }

        private void Candidates(LabelView view, TripPrediction trip, float seconds)
        {
            _count = 0;
            var target = Local(trip.Target.Local);
            _visible = view.Visible(target, out var point);
            if (view.CanProject(target))
            {
                _target = Point(point);
                _radius = Mathf.Lerp(TargetRadius * view.Scale(target.Z), Mathf.Max(SmallestJoinedRadius, _clearance + JoinedClearance),
                    _corners.Open);
            }
            Add(view, Target, trip.TargetSign, trip.Target.Local, _radius);
            _gliding = false;
            var first = trip.Phase == TripPhase.Burn;
            AddBurn(view, Burn, LabelSign.Flame, _first, trip.Departure, trip.UntilBurn > 0, first, trip.BurnSeconds, seconds);
            var second = trip.Phase == TripPhase.SecondBurn;
            var clock = !second && !_second.Opening && _burns[Clock].Aboard == 0;
            // On one orbit it has to share the first ring, but not with the arrow in it.
            var waits = trip.MeetingSeconds > 0 && !(trip.OneOrbit && _first.Opening);
            if (clock)
            {
                _columns[Clock] = _clock.Places;
            }
            AddBurn(view, Clock, clock ? LabelSign.Timer : LabelSign.Flame, _second, trip.Meeting.Local, waits, second,
                second ? trip.BurnSeconds : trip.MeetingSeconds, seconds);
            Apsides(view, trip);
            for (var key = 0; key < Capacity; key++)
            {
                var place = Local(_spots[key]);
                _points[key] = new Vector3(place.X, -place.Y, place.Z);
            }
            _pair = trip.Approaching && trip.Phase != TripPhase.Waiting && !_second.Opening &&
                Direction(view, trip.ShipMark, trip.ShipHeading, out _here, out _shipWay, out _hereCovered) &&
                Direction(view, trip.TargetMark, trip.TargetHeading, out _there, out _targetWay, out _thereCovered) &&
                Vector2.Distance(_here, _there) > ChevronsApart;
        }

        // One label for a burn, with one time: at its ring until the engines start, then it glides over to the ship.
        private void AddBurn(LabelView view, int key, LabelSign sign, MeetingRing ring, float3 place, bool waiting, bool burning,
            int seconds, float frame)
        {
            ref var burn = ref _burns[key];
            // What is seen of another trip does not count.
            var seen = _presence[key].Amount > 0 && !_bridge.Trip.Changed;
            // At a high speed the burn is over before it has got there. Then it goes on, and only leaves at the ship.
            var late = seen && !waiting && !burning && burn.Aboard is > 0 and < 1;
            // With less motion it does not glide, but goes at the ring and comes at the ship.
            var leaves = burning && burn.Aboard < 1 && seen && UiMotion.Reduced;
            if (!waiting && !burning && !late || leaves)
            {
                _columns[key] = 0;
                if (!seen)
                {
                    burn = default;
                }
                else if (burn.Aboard > 0)
                {
                    // It stands for the ship until it is gone.
                    _spots[key] = OnTheWay(burn);
                }
                return;
            }
            var before = burn.Aboard;
            burn.Aboard = waiting ? 0 : !seen ? 1 : Mathf.MoveTowards(before, 1, LabelPresence.Frame(frame) / UiMotion.Long);
            _gliding |= before != burn.Aboard;
            var aboard = Mathf.SmoothStep(0, 1, burn.Aboard);
            if (waiting)
            {
                burn.From = ring.Current ? ring.Place : place;
            }
            var spot = OnTheWay(burn);
            var at = Local(spot);
            var mark = view.Project(at);
            var apart = Vector2.Distance(Point(mark), _target);
            var room = PastCorners * (_radius + LabelCircle.Gap);
            // So near to the target the label of a flame has to stay outside its corners, or its line would cross them.
            burn.Corners = _visible && view.CanProject(at) ? Mathf.SmoothStep(1, 0, 2 * apart / room - 1) : 0;
            var radius = Mathf.Lerp(MeetingRing.Edge, _clearance, aboard);
            radius = Mathf.Lerp(radius, Mathf.Max(radius, room + apart), burn.Corners * Mathf.Max(ring.Opened, aboard));
            Add(view, key, sign, spot, radius, seconds);
            if (!waiting || ring.Opening)
            {
                Beside(view, ref burn.Side, ring, at, ref _candidates[_count - 1]);
                _candidates[_count - 1].KeepSide = waiting;
            }
            else
            {
                burn.Side = 0;
            }
        }

        private float3 OnTheWay(in BurnLabel burn) => math.lerp(burn.From, _bridge.Trip.Ship.Local, Mathf.SmoothStep(0, 1, burn.Aboard));

        // Of the arrow, and for the whole burn on the side where the label was at first. So neither covers the other.
        private void Beside(LabelView view, ref float side, MeetingRing ring, V3 at, ref LabelCandidate label)
        {
            var mark = view.Project(at);
            var way = view.Project(at + CameraPoint(ring.Way) * LittleWay) - mark;
            if (way.LengthSquared() <= LeastSquare * LeastSquare)
            {
                return;
            }
            var across = V2.Normalize(new V2(-way.Y, way.X));
            if (side == 0)
            {
                var now = _presence[label.Key].Amount > 0 ? _seats[label.Key].Bead - _seats[label.Key].Mark : label.Outward;
                side = V2.Dot(across, now) < 0 ? -SideWish : SideWish;
            }
            label.Outward = across * side;
        }

        // To the middle of a closed ring, to the edge of an open one, and only up to the ship or to the corners around both.
        private float Stop(in LabelSeat seat)
        {
            if (seat.Key is not (Clock or Burn))
            {
                return 0;
            }
            var ring = seat.Key == Burn ? _first : _second;
            var burn = _burns[seat.Key];
            var line = seat.Bead - seat.Mark;
            var way = line.LengthSquared() > 0 ? V2.Abs(V2.Normalize(line)) : V2.UnitX;
            var corners = (_radius + LabelSeat.CornerStroke + LineGap) / Mathf.Max(way.X, way.Y);
            // A ring that fades from an earlier trip lies elsewhere.
            var open = ring.Current || burn.Aboard > 0 ? ring.Opened : 0;
            return Mathf.Lerp(open * (MeetingRing.Edge + LineGap), Mathf.Lerp(_clearance, Mathf.Max(_clearance, corners), burn.Corners),
                Mathf.SmoothStep(0, 1, burn.Aboard));
        }

        private void Apsides(LabelView view, TripPrediction trip)
        {
            var shape = _bridge.Exposure.Path;
            var ends = _bridge.Exposure.Ends;
            if (!(shape.High > 0) || !math.isfinite(shape.High) || !ends.MarkLow && !ends.MarkHigh)
            {
                return;
            }
            var (pe, ap) = MapApsis.Ends(shape);
            var burning = trip.Phase == TripPhase.Burn || trip.Phase == TripPhase.SecondBurn;
            if (ends.MarkLow)
            {
                Add(view, Low, LabelSign.Pe, new float3(pe.x, 0, -pe.y), LabelSeat.DotEdge, burning ? ends.Low : null);
            }
            if (ends.MarkHigh)
            {
                Add(view, High, LabelSign.Ap, new float3(ap.x, 0, -ap.y), LabelSeat.DotEdge, burning ? ends.High : null);
            }
        }

        private void Add(LabelView view, int key, LabelSign sign, float3 spot, float radius, int? number = null)
        {
            _spots[key] = spot;
            var point = Local(spot);
            _candidates[_count++] = new LabelCandidate
            {
                Key = key, Rank = key, Sign = sign, Point = point, Radius = radius, Number = number,
                Places = _columns[key],
                Outward = view.Project(point) - view.Project(_center), MayPoint = key == Target
            };
        }

        private bool Direction(LabelView view, TripPoint marker, double heading, out Vector2 at, out Vector2 forward,
            out bool covered)
        {
            var place = Local(marker.Local);
            covered = view.BehindBody(place);
            var visible = view.Visible(place, out var pixel);
            at = Point(pixel);
            math.sincos(heading, out var sin, out var cos);
            var step = CameraPoint(new Vector3((float)cos, 0, -(float)sin));
            forward = Point(view.Project(place + step) - pixel).normalized;
            var meeting = Local(_bridge.Trip.Meeting.Local);
            var box = new LabelBox(pixel, new V2(DirectionSize));
            return visible && view.Clear(box, 2) && !view.OverShip(box, 2) &&
                (meeting.Z <= 0 || V2.Distance(pixel, view.Project(meeting)) > MeetingRing.Edge + 8) &&
                (!_visible || Vector2.Distance(at, _target) > _radius + 7);
        }

        private bool ClearOfLabels(ReadOnlySpan<LabelSeat> seats, Vector2 at)
        {
            var box = new LabelBox(Pair(at), new V2(18));
            foreach (var seat in seats)
            {
                if (seat.Box.Overlaps(box))
                {
                    return false;
                }
            }
            return !_places.Pointer.HasValue || V2.Distance(_places.Pointer.Value.Point, box.Center) > LabelPointer.Radius + 9;
        }

        private void Show(LabelView view, ReadOnlySpan<LabelSeat> seats, float seconds, bool snap)
        {
            var shown = 0;
            FloatingLabel clock = null;
            _revealing = false;
            var counted = ClockShown();
            foreach (var seat in seats)
            {
                var bit = 1 << seat.Key;
                var label = _labels[seat.Key];
                _seats[seat.Key] = seat;
                _seats[seat.Key].Stop = Stop(seat);
                // Its last label drops the clock at once, so the next one has it from the same frame on.
                var presence = Reveal(seat.Key, true, seconds, snap || seat.IsClock && counted);
                if (seat.IsClock)
                {
                    clock = label;
                }
                else if (seat.Number.HasValue)
                {
                    _columns[seat.Key] = seat.Places;
                }
                label.Follow(seat, _separator, snap || (_shown & bit) == 0 || seat.Key is Clock or Burn && _bridge.Trip.FastClock, presence);
                shown |= bit;
            }
            for (var key = 0; key < Capacity; key++)
            {
                if ((shown & (1 << key)) == 0 && _presence[key].Amount > 0)
                {
                    Leave(view, key, seconds, snap || _seats[key].IsClock && clock != null);
                }
            }
            _clock.Mirror(clock, snap);
            _shown = shown;
        }

        private bool ClockShown()
        {
            for (var key = 0; key < Capacity; key++)
            {
                if ((_shown & (1 << key)) != 0 && _seats[key].IsClock)
                {
                    return true;
                }
            }
            return false;
        }

        private void Leave(LabelView view, int key, float seconds, bool snap)
        {
            var presence = Reveal(key, false, seconds, snap);
            if (presence <= 0)
            {
                _places.ForgetSeat(key);
                return;
            }
            ref var seat = ref _seats[key];
            if (seat.Arrow && _places.Pointer is { } arrow)
            {
                seat.FollowMark(arrow.Point);
            }
            else if (!seat.Arrow && Local(_spots[key]) is var point && view.CanProject(point))
            {
                seat.FollowMark(view.Project(point));
            }
            // The ship goes on while it fades, and its wings open.
            seat.Stop = _burns[key].Aboard > 0 ? Stop(seat) : seat.Stop;
            _labels[key].PlaceInSpace(seat, presence);
        }

        private float Reveal(int key, bool visible, float seconds, bool snap)
        {
            ref var presence = ref _presence[key];
            var wasVisible = presence.Amount > 0;
            presence.Follow(visible, seconds, snap);
            if (wasVisible != (presence.Amount > 0))
            {
                _labels[key].EnableInClassList("shown", presence.Amount > 0);
            }
            _revealing |= presence.Moving;
            return presence.Amount;
        }

        private void ShowTarget(float seconds, bool snap)
        {
            var edge = _places.Pointer;
            if (edge.HasValue)
            {
                _arrow = edge.Value;
            }
            _cornerPresence.Follow(_visible && !edge.HasValue, seconds, snap);
            _arrowPresence.Follow(edge.HasValue, seconds, snap);
            _revealing |= _cornerPresence.Moving || _arrowPresence.Moving;
        }

        // At their points, wherever the labels have moved to.
        private void PlaceMarks(LabelView view, float seconds, bool snap)
        {
            Place(_low, Low, LabelSign.Pe);
            Place(_high, High, LabelSign.Ap);
            PlaceCorners(view, seconds, snap);
        }

        private void Place(SpaceMark mark, int key, LabelSign sign)
        {
            var opacity = Named(sign);
            var point = _points[key];
            if (opacity > 0 && point.z > 0)
            {
                mark.Show(point, Quaternion.identity, point.z / _focal, _beat.Scale(sign), _colors.BeadTip, opacity);
            }
            else
            {
                mark.Hide();
            }
        }

        private void PlaceCorners(LabelView view, float seconds, bool snap)
        {
            var ship = Local(_bridge.Trip.Ship.Local).Z;
            _revealing |= _corners.MakeRoom(ShipBefore(view, ship), seconds, snap);
            var opacity = TargetInk(false);
            var point = _points[Target];
            if (opacity <= 0 || point.z <= 0)
            {
                _corners.Hide();
                return;
            }
            var trip = _bridge.Trip;
            var depth = Mathf.Max(PastNear * _camera.nearClipPlane, _corners.Depth(point.z, trip.TargetReach, ship + _shipRadius));
            _corners.Show(point, depth, _focal, _radius, trip.Goal != TripGoal.Pocket, _beat.Scale(trip.TargetSign), _colors, opacity);
        }

        // Whether the ship is seen flying in before the corners. Behind the target, or behind the station beside it, it has
        // nothing to cover. Any other station is nearer than the corners or farther than the ship.
        private bool ShipBefore(LabelView view, float ship)
        {
            var trip = _bridge.Trip;
            if (!trip.Approaching || ship >= _points[Target].z ||
                Vector2.Distance(_vessel, _target) > _clearance + JoinedClearance + OrbitMarks.TargetMark.Diagonal * _radius)
            {
                return false;
            }
            foreach (var station in _stations)
            {
                var center = Local(station.xyz);
                if (math.distance(station.xyz, trip.Target.Local) < trip.TargetReach && center.Z < ship && view.Covers(center, station.w, Pair(_vessel), 0))
                {
                    return false;
                }
            }
            return true;
        }

        private float Ink(int key) => _presence[key].Amount * _seats[key].Opacity;

        private float TargetInk(bool arrow) => Mathf.Min(Ink(Target), (arrow ? _arrowPresence : _cornerPresence).Amount);

        // A dot goes with its letters, whichever label has them. With the clock the ring marks the point.
        private float Named(LabelSign sign)
        {
            var amount = 0f;
            for (var key = 0; key < Capacity; key++)
            {
                if (_seats[key].First == sign && !_seats[key].IsClock)
                {
                    amount = Mathf.Max(amount, Ink(key));
                }
            }
            return amount;
        }

        private void Clear()
        {
            _sample = -1;
            _cornerPresence = _arrowPresence = default;
            _drawn = false;
            _corners.Hide();
            _low.Hide();
            _high.Hide();
            if (_shown == 0 && !_revealing && !_visible && !_places.Pointer.HasValue && !_pair)
            {
                return;
            }
            _visible = _pair = false;
            _clock.Mirror(null, false);
            _places.Reset();
            for (var key = 0; key < Capacity; key++)
            {
                Reveal(key, false, 0, true);
            }
            _shown = 0;
            _revealing = false;
            _space.MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            var colors = _bridge.Colors;
            if (colors == null || !_bridge.Trip.Active)
            {
                return;
            }
            var pen = context.painter2D;
            Leaders(pen, colors);
            var arrow = TargetInk(true);
            if (arrow > 0)
            {
                OrbitMarks.Pointer(pen, colors, _arrow, arrow);
            }
            if (_pair)
            {
                var size = ChevronSize * _beat.Scale(LabelSign.Flame);
                OrbitMarks.Direction(pen, colors, _here, _shipWay, size, _hereCovered);
                OrbitMarks.Direction(pen, colors, _there, _targetWay, size, _thereCovered);
            }
        }

        private void Leaders(Painter2D pen, OrbitColors colors)
        {
            for (var key = 0; key < Capacity; key++)
            {
                var opacity = Ink(key);
                if (opacity <= 0)
                {
                    continue;
                }
                var seat = _seats[key];
                var size = LabelPresence.Size(_presence[key].Amount, UiMotion.Reduced);
                var markSize = key == Target ? LabelPresence.Size(TargetInk(seat.Arrow), UiMotion.Reduced) : size;
                var start = seat.Bead;
                var stop = seat.LineEnd(key == Target && !seat.Arrow, markSize, out var dot);
                if (start != stop)
                {
                    _labels[key].Point(pen, Point(start), Point(stop), colors, seat.Scale * size, opacity,
                        _beat.Still && seat.First == _beat.Sign, inkSize: size, dot: dot);
                }
            }
        }

        private V3 Local(float3 local)
        {
            return _center + CameraPoint(local);
        }

        private V3 CameraPoint(Vector3 vector)
        {
            var v = _turn * vector;
            return new V3(v.x, -v.y, v.z);
        }

        private static Vector2 Point(V2 point) => new(point.X, point.Y);
        private static V2 Pair(Vector2 point) => new(point.x, point.y);
    }
}
