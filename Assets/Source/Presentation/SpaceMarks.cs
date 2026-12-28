using System;
using System.Collections.Generic;
using Shared.Localization;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using V2 = System.Numerics.Vector2;
using V3 = System.Numerics.Vector3;

namespace SpaceJunkyard.Presentation
{
    // The flight camera has just moved. Project from the centre of the current leg, in panel points.
    internal sealed class SpaceMarks : IDisposable
    {
        private const int Target = 0;
        private const int Clock = 1;
        private const int Burn = 2;
        private const int Low = 3;
        private const int High = 4;
        private const int Capacity = 5;
        // Whether ring, dots and their labels stay, the marks pale, when a planet hides their point, as the target does.
        private const bool ThroughPlanet = false;
        // The leaders end on the roll of the ring and at the edge of a dot.
        private const float RingEdge = FaceRows.RingRadius + 1;
        private const float DotEdge = 2;
        private readonly VisualElement _space;
        private readonly SafeArea _area;
        private readonly VisualElement[] _panels;
        private readonly LabelBox[] _occupied;
        private readonly LabelBox[] _ship = new LabelBox[1];
        private readonly List<float4> _stations = new(12);
        private readonly FloatingLabel[] _labels = new FloatingLabel[Capacity];
        private readonly LabelSeats _places = new(Capacity);
        private readonly OrbitMarks.TargetMark _targetMark;
        private readonly SpaceMark _ring, _low, _high;
        private readonly LabelCandidate[] _candidates = new LabelCandidate[Capacity];
        private readonly LabelSeat[] _seats = new LabelSeat[Capacity];
        private readonly int[] _columns = new int[Capacity];
        private readonly SalvageHudSystem _bridge;
        private readonly Camera _camera;
        private readonly MeetingClock _clock;
        private (V3, float)[] _balls = new (V3, float)[4];
        private V3 _center;
        private LabelBox _sky;
        private V2 _middle;
        private float _shipRadius;
        private int _sample = -1;
        private OrbitColors _colors;
        private string _separator;
        private Quaternion _turn;
        private int _count;
        private int _blocked;
        private int _shown;
        private float _targetOpacity = 1;
        private MarkReveal _corners;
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
        private LabelBeat _beat;
        private float _ringRadius;

        internal ReadOnlySpan<VisualElement> Panels => _panels;

        internal SpaceMarks(VisualElement root, VisualElement[] others, Camera camera, SalvageHudSystem bridge,
            MeetingClock clock, Material marks)
        {
            _clock = clock;
            _bridge = bridge;
            _camera = camera;
            _space = root.Q("space");
            _targetMark = new OrbitMarks.TargetMark(_space, map: false);
            _ring = new SpaceMark("Rendezvous", "ring", _space, camera.transform, marks, 5);
            _low = new SpaceMark("Periapsis", "dot", _space, camera.transform, marks, 4);
            _high = new SpaceMark("Apoapsis", "dot", _space, camera.transform, marks, 4);
            _area = root.Q<SafeArea>();
            var panels = root.Query(className: "panel").ToList();
            if (root.Q("refusal") is VisualElement refusal)
            {
                panels.Add(refusal);
            }
            foreach (var other in others)
            {
                panels.AddRange(other.Query(className: "panel").ToList());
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
            _targetMark.Dispose();
            _ring.Dispose();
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
                    hit.Offer(_labels[key], false, key != Target || _targetOpacity > 0);
                }
            }
            if (_visible)
            {
                hit.Corners(_space, _space.LocalToWorld(_target), _radius, _bridge.Trip.TargetSign, false,
                    (_space.LocalToWorld(_vessel), _clearance), _targetMark.Visible);
            }
        }

        internal void Highlight(LabelBeat beat)
        {
            if (_beat.Same(beat))
            {
                return;
            }
            if (_bridge.Trip.Approaching && (_beat.Sign == LabelSign.Timer || beat.Sign == LabelSign.Timer))
            {
                _bridge.SizeRing(_ringRadius * beat.Scale(LabelSign.Timer));
            }
            _ring.Grow(beat.Scale(LabelSign.Timer));
            _low.Grow(beat.Scale(LabelSign.Pe));
            _high.Grow(beat.Scale(LabelSign.Ap));
            _labels[Burn].BurnMark(beat.AtShip(_bridge.Trip.ToCutoff));
            _beat = beat;
            _space.MarkDirtyRepaint();
        }

        internal void Project(Vector3 centerFromCamera)
        {
            var trip = _bridge.Trip;
            if (_space.panel == null)
            {
                return;
            }
            if (!trip.Active || _bridge.Colors == null || !(_space.layout.height > 0))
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
                _corners = default;
                Array.Clear(_columns, 0, _columns.Length);
            }
            var view = View();
            var now = Time.unscaledTimeAsDouble;
            Candidates(view, trip, now);
            var seats = _places.Place(view, _candidates.AsSpan(0, _count), 4, now,
                _pair ? (Pair(_here), Pair(_there)) : null);
            if (_pair && (!ClearOfLabels(seats, _here) || !ClearOfLabels(seats, _there) || NearStation(view)))
            {
                _pair = false;
            }
            Show(seats, trip.Changed);
            PlaceMarks(view);
            _space.MarkDirtyRepaint();
        }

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
            var focal = _space.layout.height / (2 * Mathf.Tan(0.5f * _camera.fieldOfView * Mathf.Deg2Rad));
            var middle = Pair(_space.contentRect.center);
            var sky = Box(_area);
            var separator = LocalizerHost.Current?.Language.Culture.NumberFormat.NumberDecimalSeparator ?? ".";
            var panels = PanelsChanged();
            var stations = OrbitExposure.Remember(_bridge.Stations, _stations);
            if (!moved && !panels && !stations && !_places.Gliding && !_corners.Moving &&
                Time.unscaledTimeAsDouble < _places.RecheckAt &&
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

        private LabelView View()
        {
            var ship = Local(_bridge.Trip.Ship.Local);
            var position = _middle + new V2(ship.X, ship.Y) * (_focal / Mathf.Max(0.001f, ship.Z));
            _vessel = Point(position);
            _clearance = Mathf.Max(6, _shipRadius * _focal / Mathf.Max(0.001f, ship.Z - _shipRadius));
            _ship[0] = new LabelBox(position, new V2(_clearance * 2));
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
                _occupied.AsSpan(0, _blocked), _ship, _balls.AsSpan(0, bodies.Count));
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

        private void Candidates(LabelView view, TripPrediction trip, double now)
        {
            _count = 0;
            var target = Local(trip.Target.Local);
            _radius = trip.Phase == TripPhase.Arrived ? Mathf.Max(12, _clearance + 4) : 14 * view.Scale(target.Z);
            _visible = view.Visible(target, out var point, throughBodies: true);
            _target = Point(point);
            if (_visible)
            {
                _corners.Show(view.BehindBody(target), now);
            }
            else
            {
                _corners = default;
            }
            Add(view, Target, trip.TargetSign, target, _radius);
            if (trip.Approaching)
            {
                var meeting = Local(trip.Meeting.Local);
                // The orbits end under the roll.
                _ringRadius = FaceRows.RingRadius * PointAt(meeting);
                _bridge.SizeRing(_ringRadius * _beat.Scale(LabelSign.Timer));
                _columns[Clock] = _clock.Places;
                Add(view, Clock, LabelSign.Timer, meeting, RingEdge, trip.MeetingSeconds);
            }
            if (trip.UntilBurn > 0)
            {
                Add(view, Burn, LabelSign.Flame, Local(trip.ShipMark.Local), 7, trip.BurnSeconds);
            }
            else if (trip.ToCutoff > 0)
            {
                Add(view, Burn, LabelSign.Flame, Local(trip.Ship.Local), _clearance, trip.BurnSeconds);
            }
            else
            {
                _columns[Burn] = 0;
            }
            Apsides(view, trip);
            _pair = trip.Approaching && (trip.Bars || trip.Phase != TripPhase.Waiting) &&
                Direction(view, trip.ShipMark, trip.ShipHeading, out _here, out _shipWay) &&
                Direction(view, trip.TargetMark, trip.TargetHeading, out _there, out _targetWay) &&
                Vector2.Distance(_here, _there) > 16;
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
                Add(view, Low, LabelSign.Pe, Local(new float3(pe.x, 0, -pe.y)), DotEdge, burning ? ends.Low : null);
            }
            if (ends.MarkHigh)
            {
                Add(view, High, LabelSign.Ap, Local(new float3(ap.x, 0, -ap.y)), DotEdge, burning ? ends.High : null);
            }
        }

        private void Add(LabelView view, int key, LabelSign sign, V3 point, float radius, int? number = null)
        {
            _candidates[_count++] = new LabelCandidate
            {
                Key = key, Rank = key, Sign = sign, Point = point, Radius = radius, Number = number,
                Places = _columns[key],
                Outward = view.Project(point) - view.Project(_center), MayPoint = key == Target,
                Through = ThroughPlanet
            };
        }

        private bool Direction(LabelView view, TripPoint marker, double heading, out Vector2 at, out Vector2 forward)
        {
            var place = Local(marker.Local);
            var visible = view.Visible(place, out var pixel);
            at = Point(pixel);
            math.sincos(heading, out var sin, out var cos);
            var step = CameraPoint(new Vector3((float)cos, 0, -(float)sin));
            forward = Point(view.Project(place + step) - pixel).normalized;
            var meeting = Local(_bridge.Trip.Meeting.Local);
            return visible && view.Clear(new LabelBox(pixel, new V2(14)), 2) &&
                (meeting.Z <= 0 || V2.Distance(pixel, view.Project(meeting)) > 18) &&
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

        private void Show(ReadOnlySpan<LabelSeat> seats, bool changed)
        {
            if (_targetOpacity != _places.TargetOpacity)
            {
                _targetOpacity = _places.TargetOpacity;
                _labels[Target].parent.style.opacity = _targetOpacity;
            }
            var shown = 0;
            FloatingLabel clock = null;
            foreach (var seat in seats)
            {
                var bit = 1 << seat.Key;
                var label = _labels[seat.Key];
                _seats[seat.Key] = seat;
                if (seat.IsClock)
                {
                    clock = label;
                }
                else if (seat.Number.HasValue)
                {
                    _columns[seat.Key] = seat.Places;
                }
                label.Follow(seat, _separator, changed || (_shown & bit) == 0 || seat.Key == Burn && _bridge.Trip.FastClock);
                shown |= bit;
            }
            _clock.Mirror(clock, changed);
            Reveal(shown);
        }

        // At their points, wherever the labels have moved to.
        private void PlaceMarks(LabelView view)
        {
            Place(view, _ring, Clock, LabelSign.Timer);
            Place(view, _low, Low, LabelSign.Pe);
            Place(view, _high, High, LabelSign.Ap);
        }

        private void Place(LabelView view, SpaceMark mark, int key, LabelSign sign)
        {
            for (var i = 0; i < _count; i++)
            {
                var point = _candidates[i].Point;
                if (_candidates[i].Key == key && (key == Clock || Named(sign)) && (ThroughPlanet || !view.BehindBody(point)))
                {
                    mark.Show(new Vector3(point.X, -point.Y, point.Z), PointAt(point), _beat.Scale(sign), _colors.BeadTip);
                    return;
                }
            }
            mark.Hide();
        }

        // A dot goes with its letters, whichever label has them. With the clock the ring marks the point.
        private bool Named(LabelSign sign)
        {
            for (var key = 0; key < Capacity; key++)
            {
                if ((_shown & (1 << key)) != 0 && _seats[key].First == sign && !_seats[key].IsClock)
                {
                    return true;
                }
            }
            return false;
        }

        // How large a point of the screen is at this depth.
        private float PointAt(V3 place) => Mathf.Max(0.01f, place.Z) / _focal;

        private void Reveal(int shown)
        {
            var changed = shown ^ _shown;
            for (var i = 0; i < Capacity; i++)
            {
                if ((changed & (1 << i)) != 0)
                {
                    _labels[i].EnableInClassList("still", UiMotion.Reduced);
                    _labels[i].EnableInClassList("shown", (shown & (1 << i)) != 0);
                }
            }
            _shown = shown;
        }

        private void Clear()
        {
            _sample = -1;
            _corners = default;
            _ring.Hide();
            _low.Hide();
            _high.Hide();
            if (_shown == 0 && !_visible && !_places.Pointer.HasValue && !_pair)
            {
                return;
            }
            _visible = _pair = false;
            _clock.Mirror(null, false);
            _places.Reset();
            Reveal(0);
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
            var trip = _bridge.Trip;
            Leaders(pen, colors);
            if (_visible)
            {
                _targetMark.Draw(context, colors, _target, _radius, _vessel, _clearance,
                    trip.Phase == TripPhase.Arrived, trip.Goal != TripGoal.Pocket, _beat.Scale(trip.TargetSign), _corners.Full);
            }
            else if (_places.Pointer is LabelPointer pointer)
            {
                OrbitMarks.Pointer(pen, colors, pointer);
            }
            if (_pair)
            {
                var size = (trip.Bars ? 6 : 4) * _beat.Scale(LabelSign.Flame);
                OrbitMarks.Direction(pen, colors, _here, _shipWay, trip.Bars, size);
                OrbitMarks.Direction(pen, colors, _there, _targetWay, trip.Bars, size);
            }
        }

        private void Leaders(Painter2D pen, OrbitColors colors)
        {
            for (var key = 0; key < Capacity; key++)
            {
                if ((_shown & (1 << key)) == 0)
                {
                    continue;
                }
                var seat = _seats[key];
                var start = seat.Bead;
                var stop = seat.LeaderEnd(key == Target && _visible);
                if (start != stop && ClearLine(key, start, stop))
                {
                    _labels[key].Point(pen, Point(start), Point(stop), colors, seat.Scale, key == Target ? _targetOpacity : 1,
                        _beat.Still && seat.First == _beat.Sign);
                }
            }
        }

        private bool ClearLine(int key, V2 start, V2 end)
        {
            if (key != Target && _visible &&
                new LabelBox(Pair(_target), new V2(2 * _radius)).Crosses(start, end, 4))
            {
                return false;
            }
            if (!LabelView.ClearLine(_occupied.AsSpan(0, _blocked), start, end))
            {
                return false;
            }
            for (var i = 0; i < Capacity; i++)
            {
                if (i != key && (_shown & (1 << i)) != 0 && _seats[i].Box.Crosses(start, end, 1))
                {
                    return false;
                }
            }
            return true;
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
