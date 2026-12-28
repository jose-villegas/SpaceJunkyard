using Shared.Localization;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using static SpaceJunkyard.Presentation.OrbitMarks;

namespace SpaceJunkyard.Presentation
{
    // Keep the opposite apsis in view while the camera stays close to the engines.
    internal sealed class OrbitMap : System.IDisposable
    {
        private readonly VisualElement _panel;
        private readonly VisualElement _tracks;
        private readonly VisualElement _arrivalRow;
        private readonly VisualElement _times;
        private readonly Label _state;
        private readonly FloatingLabel _clock;
        private readonly FloatingLabel _folded;
        private readonly FloatingLabel _flame;
        private readonly FloatingLabel _low;
        private readonly FloatingLabel _high;
        private readonly FloatingLabel _pe;
        private readonly FloatingLabel _ap;
        private readonly MapReader _reader;
        private readonly TargetMark _targetMark;
        private ILocalizer _text;
        private int _seconds = -1;
        private int _burnPlaces;
        private int _lowPlaces;
        private int _highPlaces;
        private bool _resizeRadii;
        private OrbitShape _shape;
        private MapEnds _ends;
        private MapApsis _near;
        private MapApsis _far;
        private OrbitExposure _exposure;
        private int _revision = -1;
        private bool _sunlit;
        private double _remaining;
        private TripPrediction _trip;
        private double _radius;
        private int _light = -1;
        private int _burnTime = -1;
        private TripPhase _phase;
        private float3 _ship;
        private bool _burning;
        private Vector2 _center;
        private float _extent;
        private float _scale;
        private bool _drawn;
        private OrbitColors _colors;
        private LabelBeat _beat;

        internal MeetingClock Meeting { get; } = new();
        internal float ShipRadius => 7 * _beat.AtShip(_trip.ToCutoff);

        // The spoken forms keep the full names in the player's language.
        internal string ArrivalName
        {
            get
            {
                if (_burnTime <= 0)
                {
                    return _seconds > 0 ? MeetingName : _state.text;
                }
                var burn = _trip.UntilBurn > 0
                    ? _text.Format("map.ignition", "m", _burnTime / 60, "s", _burnTime % 60)
                    : $"{_text.Get("yard.burn")} {_burnTime / 60}:{_burnTime % 60:00}";
                return _seconds > 0 ? $"{burn}, {MeetingName}" : burn;
            }
        }
        internal string RadiiName
        {
            get
            {
                var pe = _ends.Low is int low ? _text.Format("map.pe", "p", low / 10.0) : "";
                var ap = _ends.High is int high ? _text.Format("map.ap", "a", high / 10.0) : "";
                return pe.Length == 0 ? ap : ap.Length == 0 ? pe : $"{pe} · {ap}";
            }
        }
        internal string ToggleName => _text?.Get("hud.orbit") ?? "";
        internal string FoldedName => _seconds > 0 ? MeetingName : "";
        internal string RadiiHint => _ends.Round ? _text.Get("label.round") :
            string.Join("\n", _ends.MarkLow ? _text.Get("label.lowest") : "", _ends.MarkHigh ? _text.Get("label.highest") : "").Trim();
        private string MeetingName => _text.Format("map.arrival", "m", _seconds / 60, "s", _seconds % 60);

        internal OrbitMap(VisualElement panel)
        {
            _panel = panel;
            _tracks = panel.Q("tracks");
            _targetMark = new TargetMark(_tracks, map: true);
            _arrivalRow = panel.Q("arrival");
            _state = panel.Q<Label>("arrival-time");
            _folded = new FloatingLabel(panel.Q("orbit-toggle").Q(className: "closed-face"), "folded-clock", null, true);
            _times = new VisualElement { name = "map-times", pickingMode = PickingMode.Ignore };
            _arrivalRow.Add(_times);
            _times.RegisterCallback<GeometryChangedEvent>(FitTimes);
            _arrivalRow.RegisterCallback<GeometryChangedEvent>(FitTimes);
            _flame = new FloatingLabel(_times, "map-burn", LabelSign.Flame, true);
            _flame.AddToClassList(Shared.Press.Presses.PressClass);
            _clock = new FloatingLabel(_times, "map-clock", LabelSign.Timer, true, true);
            var radii = panel.Q("radii");
            _low = new FloatingLabel(radii, "pe-value", LabelSign.Pe, true);
            _high = new FloatingLabel(radii, "ap-value", LabelSign.Ap, true);
            _pe = new FloatingLabel(_tracks, "pe", LabelSign.Pe);
            _ap = new FloatingLabel(_tracks, "ap", LabelSign.Ap);
            _reader = new MapReader(panel, _arrivalRow, radii, this);
            _tracks.RegisterCallback<GeometryChangedEvent>(Resize);
            _pe.RegisterCallback<GeometryChangedEvent>(Resize);
            _ap.RegisterCallback<GeometryChangedEvent>(Resize);
            _tracks.generateVisualContent += Draw;
        }

        public void Dispose()
        {
            _tracks.generateVisualContent -= Draw;
            _tracks.UnregisterCallback<GeometryChangedEvent>(Resize);
            _pe.UnregisterCallback<GeometryChangedEvent>(Resize);
            _ap.UnregisterCallback<GeometryChangedEvent>(Resize);
            _times.UnregisterCallback<GeometryChangedEvent>(FitTimes);
            _arrivalRow.UnregisterCallback<GeometryChangedEvent>(FitTimes);
            _reader.Dispose();
            _targetMark.Dispose();
            _pe.Dispose();
            _ap.Dispose();
            _low.Dispose();
            _high.Dispose();
            _clock.Dispose();
            _folded.Dispose();
            _flame.Dispose();
            _times.RemoveFromHierarchy();
        }

        internal void Paint(OrbitColors colors)
        {
            _colors = colors;
            _tracks.MarkDirtyRepaint();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            _seconds = int.MinValue;
            _burnTime = -1;
            _shape = default;
            _reader.ArrivalChanged();
        }

        internal void RefreshReader()
        {
            _reader.Refresh();
        }

        internal void Offer(ref LabelHit hit)
        {
            if (!_panel.ClassListContains("open") || _panel.resolvedStyle.display == DisplayStyle.None ||
                !(_tracks.layout.height > 0) || _trip == null)
            {
                return;
            }
            hit.Offer(_low, true, _ends.Low.HasValue);
            hit.Offer(_high, true, _ends.High.HasValue);
            hit.Offer(_pe, true, _pe.ClassListContains("shown"));
            hit.Offer(_ap, true, _ap.ClassListContains("shown"));
            hit.Offer(_flame, true, _burnTime > 0);
            hit.Offer(_clock, true, _seconds > 0);
            if (_trip.Active && _scale > 0)
            {
                var center = _tracks.LocalToWorld(Project(_trip.Target.Local));
                hit.Corners(_tracks, center, _trip.Phase == TripPhase.Arrived ? 8 : 5, _trip.TargetSign, true,
                    (_tracks.LocalToWorld(Project(_ship)), ShipRadius), _targetMark.Visible);
            }
        }

        internal void Highlight(LabelBeat beat)
        {
            if (_beat.Same(beat))
            {
                return;
            }
            Emphasize(_pe, LabelSign.Pe, beat);
            Emphasize(_ap, LabelSign.Ap, beat);
            _beat = beat;
            _tracks.MarkDirtyRepaint();
        }

        private void Emphasize(FloatingLabel label, LabelSign sign, LabelBeat beat)
        {
            if (_beat.Sign == sign || beat.Sign == sign)
            {
                label.style.scale = beat.Scale(sign) == 1 ? StyleKeyword.Null : new Scale(Vector2.one * beat.Scale(sign));
            }
        }

        internal void Folded(TripPrediction trip, bool justFolded)
        {
            Follow(trip);
            var seconds = trip.MeetingSeconds;
            Meeting.Publish(trip, _folded, justFolded);
            if (seconds == _seconds && !justFolded)
            {
                return;
            }
            if (justFolded || _seconds <= 0 || seconds == 0)
            {
                _folded.EnableInClassList("flying", seconds > 0);
            }
            _seconds = seconds;
            _reader.ArrivalChanged();
        }

        internal void Show(Orbiter ship, OrbitTransfer flight, TripPrediction trip, OrbitExposure exposure, bool sunlit)
        {
            if (ship.Radius <= 0)
            {
                return;
            }
            Follow(trip);
            UpdateArrival(trip);
            UpdateBurn(trip);
            var position = ship.CalculateCurrentEllipticalPosition(default);
            var shape = exposure.Path;
            var reach = trip.PlannedReach;
            var changed = _resizeRadii || !_shape.SamePath(shape) || _radius != reach ||
                _ends.Low != exposure.Ends.Low || _ends.High != exposure.Ends.High;
            if (!changed && !trip.Changed && _phase == trip.Phase && _light == exposure.TripRevision &&
                _revision == exposure.Revision && _sunlit == sunlit &&
                _remaining == flight.Remaining && _scale > 0 &&
                math.distancesq(position, _ship) * _scale * _scale < 0.0625f)
            {
                // Skip subpixel motion on a circular orbit, and a trip while the time is stopped.
                return;
            }
            _exposure = exposure;
            _revision = exposure.Revision;
            _sunlit = sunlit;
            _remaining = flight.Remaining;
            _ship = position;
            _phase = trip.Phase;
            _light = exposure.TripRevision;
            _radius = reach;
            _burning = flight.Burning;
            if (changed)
            {
                UpdateRadii(shape, exposure.Ends);
                Place();
            }
            _tracks.MarkDirtyRepaint();
        }

        private void Follow(TripPrediction trip)
        {
            _trip = trip;
            if (trip.Changed)
            {
                _seconds = int.MinValue;
                _burnTime = -1;
                _burnPlaces = _lowPlaces = _highPlaces = 0;
                _resizeRadii = true;
            }
        }

        private void UpdateRadii(OrbitShape shape, MapEnds ends)
        {
            var snap = _shape.High <= 0;
            _shape = shape;
            if (!snap && !_resizeRadii && _ends.Low == ends.Low && _ends.High == ends.High)
            {
                return;
            }
            _resizeRadii = false;
            var separator = _text.Language.Culture.NumberFormat.NumberDecimalSeparator;
            ShowEnd(_low, ref _lowPlaces, ends.Low, separator, snap || !_ends.Low.HasValue);
            ShowEnd(_high, ref _highPlaces, ends.High, separator, snap || !_ends.High.HasValue);
            _ends = ends;
            _reader.RadiiChanged();
        }

        private static void ShowEnd(FloatingLabel row, ref int places, int? number, string separator, bool snap)
        {
            row.EnableInClassList("absent", !number.HasValue);
            if (number.HasValue)
            {
                row.Show(number.Value, LabelNumber.Tenths, ref places, snap, separator);
            }
        }

        private void UpdateArrival(TripPrediction trip)
        {
            var seconds = trip.Approaching ? trip.MeetingSeconds : trip.Phase == TripPhase.Arrived ? 0 : -1;
            Meeting.Publish(trip, _clock, _seconds <= 0 && seconds > 0);
            if (seconds == _seconds && !trip.Changed)
            {
                return;
            }
            var snap = _seconds <= 0 || trip.Changed;
            _seconds = seconds;
            if (snap || seconds <= 0)
            {
                _arrivalRow.EnableInClassList("flying", seconds > 0);
            }
            if (seconds > 0)
            {
                _clock.Signs(trip.TargetSign, LabelSign.Timer, true);
            }
            else
            {
                _state.text = _text.Get(seconds == 0 ? "map.matched" : "hud.orbit");
            }
            _reader.ArrivalChanged();
        }

        private void UpdateBurn(TripPrediction trip)
        {
            var seconds = trip.BurnSeconds;
            if (seconds == _burnTime && !trip.Changed)
            {
                return;
            }
            if (_burnTime <= 0 || seconds == 0)
            {
                _arrivalRow.EnableInClassList("burn", seconds > 0);
            }
            if (seconds > 0)
            {
                _flame.Show(seconds, LabelNumber.Seconds, ref _burnPlaces, _burnTime <= 0 || trip.Changed || trip.FastClock);
            }
            else
            {
                _burnPlaces = 0;
            }
            _burnTime = seconds;
            _times.EnableInClassList("long-wait", seconds > 0 && Meeting.Places + _burnPlaces >= 10);
            _reader.ArrivalChanged();
        }

        // Two long waits share the space to the left of the toggle. Preserve the digit columns.
        private void FitTimes(GeometryChangedEvent evt)
        {
            var width = _times.layout.width;
            var room = _arrivalRow.contentRect.width;
            if (_times.panel != null && width > 0 && room > 0)
            {
                _times.style.scale = new Scale(new Vector2(Mathf.Min(1, room / width), 1));
            }
        }

        private void Resize(GeometryChangedEvent evt)
        {
            if (_tracks.panel == null)
            {
                return;
            }
            Place();
            _tracks.MarkDirtyRepaint();
        }

        private void Place()
        {
            _center = _tracks.contentRect.center;
            _extent = Mathf.Min(_center.x, _center.y) - 13;
            // Folding or covering the map leaves the signs as they were. Only a change in flight fades.
            if (!(_extent > 0))
            {
                _drawn = false;
                _scale = 0;
                return;
            }
            _tracks.EnableInClassList("live", _drawn);
            _scale = _shape.High > 0 ? _extent / (float)math.max(_radius, _shape.High) : 0;
            _pe.EnableInClassList("shown", _scale > 0 && _ends.MarkLow);
            _ap.EnableInClassList("shown", _scale > 0 && _ends.MarkHigh);
            if (_scale <= 0 || !_ends.MarkLow && !_ends.MarkHigh)
            {
                _near = _far = default;
                return;
            }
            var (low, high) = MapApsis.Ends(_shape);
            PlaceEnd(_pe, ref _near, low, _ends.MarkLow);
            PlaceEnd(_ap, ref _far, high, _ends.MarkHigh);
        }

        private void PlaceEnd(FloatingLabel sign, ref MapApsis seat, float2 point, bool marked)
        {
            if (!marked)
            {
                seat = default;
            }
            else if (sign.layout.width > 0 && sign.layout.height > 0)
            {
                seat.Place(point * _scale, _center.y, _extent, (float2)sign.layout.size * 0.5f);
                sign.Move(_center + (Vector2)seat.Seat);
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_scale <= 0 || _colors == null || _exposure == null)
            {
                return;
            }
            _drawn = true;
            var pen = context.painter2D;
            if (_ends.MarkLow)
            {
                DrawPoint(pen, _pe, _near);
            }
            if (_ends.MarkHigh)
            {
                DrawPoint(pen, _ap, _far);
            }
            // Smaller on the smallest map, or it would cover a low orbit.
            Dot(pen, _center, Mathf.Min(15, 0.45f * _extent), _colors.Planet);
            if (_trip.Approaching)
            {
                pen.strokeColor = Faint(_colors.Target);
                pen.lineWidth = 2;
                pen.BeginPath();
                pen.Arc(_center, (float)_trip.TargetRadius * _scale, 0, 360);
                pen.Stroke();
            }
            DrawDashes(pen, true);
            DrawDashes(pen, false);
            if (_trip.Approaching)
            {
                DrawPaths(pen);
            }
            var ship = Project(_ship);
            if (_trip.Active)
            {
                var target = Project(_trip.Target.Local);
                var joined = _trip.Phase == TripPhase.Arrived;
                _targetMark.Draw(context, _colors, target, joined ? 8 : 5, ship, ShipRadius, joined,
                    _trip.Goal != TripGoal.Pocket, _beat.Scale(_trip.TargetSign));
            }
            Dot(pen, ship, ShipRadius, _burning ? _colors.Target : _sunlit ? _colors.Orbit : _colors.Shadow);
            Dot(pen, ship, 4, _colors.Ship);
        }

        private void DrawPaths(Painter2D pen)
        {
            var target = _trip.TargetPath;
            pen.strokeColor = _colors.Target;
            pen.lineWidth = 2;
            pen.BeginPath();
            pen.MoveTo(Project(target[0].Local));
            for (var i = 1; i < target.Count; i++)
            {
                pen.LineTo(Project(target[i].Local));
            }
            pen.Stroke();
            DrawRoute(pen, false);
            DrawRoute(pen, true);
            var meeting = Project(_trip.Meeting.Local);
            Ring(pen, _colors, meeting, _beat.Scale(LabelSign.Timer));
            if (_extent > 50 && (_trip.Bars || _phase != TripPhase.Waiting))
            {
                DrawDirections(pen, meeting);
            }
        }

        private void DrawDirections(Painter2D pen, Vector2 meeting)
        {
            var here = Project(_trip.ShipMark.Local);
            var there = Project(_trip.TargetMark.Local);
            if (Vector2.Distance(here, there) > 10 && Clear(here, meeting) && Clear(there, meeting))
            {
                var size = 3.5f * _beat.Scale(LabelSign.Flame);
                Direction(pen, _colors, here, Forward(_trip.ShipHeading), _trip.Bars, size);
                Direction(pen, _colors, there, Forward(_trip.TargetHeading), _trip.Bars, size);
            }
        }

        private bool Clear(Vector2 point, Vector2 meeting)
        {
            return Vector2.Distance(point, meeting) > 10 && Vector2.Distance(point, Project(_ship)) > 12 &&
                Vector2.Distance(point, Project(_trip.Target.Local)) > 11;
        }

        private static Vector2 Forward(double heading)
        {
            math.sincos(heading, out var sin, out var cos);
            return new Vector2((float)cos, (float)sin);
        }

        private void DrawRoute(Painter2D pen, bool light)
        {
            var length = _exposure.Length * _scale;
            if (length <= 0)
            {
                return;
            }
            var step = Mathf.Max(5, _extent * 0.14f);
            var width = step * (light ? 0.62f : 0.40f);
            pen.strokeColor = light ? _colors.Orbit : _colors.Shadow;
            pen.lineWidth = 3;
            pen.BeginPath();
            for (var i = 0f; i < length; i += step)
            {
                var sample = Mathf.RoundToInt((OrbitExposure.Samples - 1) * (i / length));
                if ((_exposure.Planned[sample] > 0) == light)
                {
                    pen.MoveTo(RoutePoint(i / length));
                    pen.LineTo(RoutePoint(Mathf.Min(1, (i + width) / length)));
                }
            }
            pen.Stroke();
        }

        private Vector2 RoutePoint(float t)
        {
            var at = t * (OrbitExposure.Samples - 1);
            var i = math.min((int)at, OrbitExposure.Samples - 2);
            return Project(math.lerp(_exposure.Route[i], _exposure.Route[i + 1], at - i));
        }

        private void DrawPoint(Painter2D pen, FloatingLabel label, MapApsis point)
        {
            var mark = _center + (Vector2)point.Mark;
            label.Point(pen, _center + (Vector2)point.Seat, mark, _colors, strong: _beat.Still && label.First.Sign == _beat.Sign);
            Dot(pen, mark, 2 * _beat.Scale(label.First.Sign), _colors.Target);
        }

        private void DrawDashes(Painter2D pen, bool sunlit)
        {
            const int dashes = 44;
            var halfWidth = sunlit ? 0.31 : 0.20;
            pen.strokeColor = Faint(sunlit ? _colors.Orbit : _colors.Shadow);
            pen.lineWidth = 3;
            pen.BeginPath();
            for (var i = 0; i < dashes; i++)
            {
                var sample = (int)math.round(OrbitExposure.Samples * (i + 0.5) / dashes);
                if ((_exposure.Light[sample] > 0) != sunlit)
                {
                    continue;
                }
                pen.MoveTo(Project(_shape.Point(2 * math.PI_DBL * (i + 0.5 - halfWidth) / dashes)));
                pen.LineTo(Project(_shape.Point(2 * math.PI_DBL * (i + 0.5 + halfWidth) / dashes)));
            }
            pen.Stroke();
        }

        private Vector2 Project(float3 point)
        {
            return _center + new Vector2(point.x, -point.z) * _scale;
        }

        private Color Faint(Color color)
        {
            color.a *= _trip.Approaching ? 0.3f : 1;
            return color;
        }
    }
}
