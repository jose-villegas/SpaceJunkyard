using System.Linq;
using Shared.Localization;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using static SpaceJunkyard.Presentation.Flight.OrbitMarks;

namespace SpaceJunkyard.Presentation.Flight
{
    // Keep the opposite apsis in view while the camera stays close to the engines.
    internal sealed class OrbitMap : System.IDisposable
    {
        // From the middle of the plot to its edge, in points.
        private const float RoomForChevrons = 50;
        private readonly VisualElement _panel;
        private readonly VisualElement _tracks;
        private readonly VisualElement _arrivalRow;
        private readonly VisualElement _times;
        private readonly VisualElement _hollow;
        private readonly Label _state;
        private readonly FloatingLabel _clock;
        private readonly FloatingLabel _folded;
        private readonly FloatingLabel _flame;
        private readonly FloatingLabel _pe;
        private readonly FloatingLabel _ap;
        private readonly MapReader _reader;
        private readonly TargetMark _targetMark;
        private readonly IVisualElementScheduledItem _turnLabels;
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
        private LabelPresence _nearFace;
        private LabelPresence _farFace;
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
        private bool _aside;
        private string _place = "";

        // The page of the stations is in view instead.
        internal bool Aside
        {
            get => _aside;
            set
            {
                _aside = value;
                if (!_aside)
                {
                    Place();
                }
                _reader.Refresh();
            }
        }
        // Who flies, and to which station.
        internal string Ship { private get; set; } = "";
        internal string Destination
        {
            set
            {
                if (_place != value)
                {
                    _place = value;
                    _clock.Word = value;
                    _reader.ArrivalChanged();
                }
            }
        }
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
        internal string ToggleName => _text == null ? "" : $"{_text.Get("hud.map")}, {_text.Get(_aside ? "hud.stations" : "hud.orbit")}";
        internal string FoldedName => _seconds > 0 ? string.Join(", ", new[] { Ship, _place, MeetingName }.Where(name => name.Length > 0)) : "";
        internal string RadiiHint => _ends.Round ? _text.Get("label.round") :
            string.Join("\n", _ends.MarkLow ? _text.Get("label.lowest") : "", _ends.MarkHigh ? _text.Get("label.highest") : "").Trim();
        // What moves a number when it changes its size: the plot, and in front of the digits the bead moves too.
        private VisualElement[] Seated => new[] { _tracks, _pe, _ap, _pe.First, _ap.First };
        private string MeetingName => _text.Format("map.arrival", "m", _seconds / 60, "s", _seconds % 60);

        internal OrbitMap(VisualElement panel)
        {
            _panel = panel;
            _tracks = panel.Q("tracks");
            _targetMark = new TargetMark(_tracks);
            _arrivalRow = panel.Q("arrival");
            _hollow = panel.Q("arrival-state");
            _state = panel.Q<Label>("arrival-time");
            _folded = new FloatingLabel(panel.Q("orbit-toggle").Q(className: "closed-face"), "folded-clock", null, true);
            _times = new VisualElement { name = "map-times", pickingMode = PickingMode.Ignore };
            _arrivalRow.Add(_times);
            _arrivalRow.RegisterCallback<GeometryChangedEvent>(FitState);
            _flame = new FloatingLabel(_times, "map-burn", LabelSign.Flame, true);
            _flame.AddToClassList(Shared.Press.Presses.PressClass);
            _clock = new FloatingLabel(_times, "map-clock", LabelSign.Timer, true, true);
            _flame.AddWord(optional: true);
            _clock.AddWord(optional: false);
            _pe = new FloatingLabel(_tracks, "pe", LabelSign.Pe, true);
            _ap = new FloatingLabel(_tracks, "ap", LabelSign.Ap, true);
            _reader = new MapReader(panel, _arrivalRow, _tracks, this);
            foreach (var part in Seated)
            {
                part.RegisterCallback<GeometryChangedEvent>(Resize);
            }
            _tracks.generateVisualContent += Draw;
            _turnLabels = _tracks.schedule.Execute(TurnLabels).Every(0);
            _turnLabels.Pause();
        }

        public void Dispose()
        {
            _tracks.generateVisualContent -= Draw;
            _turnLabels.Pause();
            foreach (var part in Seated)
            {
                part.UnregisterCallback<GeometryChangedEvent>(Resize);
            }
            _arrivalRow.UnregisterCallback<GeometryChangedEvent>(FitState);
            _reader.Dispose();
            _targetMark.Dispose();
            _pe.Dispose();
            _ap.Dispose();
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
            hit.Offer(_pe, true, _ends.Low.HasValue && _nearFace.Amount > 0);
            hit.Offer(_ap, true, _ends.High.HasValue && _farFace.Amount > 0);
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
            Emphasize(_pe, LabelSign.Pe, beat, _near.Opacity, _nearFace.Amount);
            Emphasize(_ap, LabelSign.Ap, beat, _far.Opacity, _farFace.Amount);
            _beat = beat;
            _tracks.MarkDirtyRepaint();
        }

        private void Emphasize(FloatingLabel label, LabelSign sign, LabelBeat beat, float opacity, float presence)
        {
            if (_beat.Sign == sign || beat.Sign == sign)
            {
                label.PresentOnMap(presence, _scale > 0 ? opacity : 1, beat.Scale(sign));
            }
        }

        internal void Folded(TripPrediction trip, bool justFolded)
        {
            Follow(trip);
            // Only a trip that is under way. One that is just looked at belongs to the open map.
            var seconds = trip.Previewed ? 0 : trip.MeetingSeconds;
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

        internal void Show(Orbiter ship, OrbitTransfer flight, TripPrediction trip, OrbitExposure exposure, bool sunlit,
            ShipFlight? live = null)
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
            _burning = (live ?? ShipFlight.Of(flight, default)).Burning;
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
                _near = _far = default;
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
            ShowEnd(_pe, ref _lowPlaces, ends.Low, separator, snap || !_ends.Low.HasValue);
            ShowEnd(_ap, ref _highPlaces, ends.High, separator, snap || !_ends.High.HasValue);
            _ends = ends;
            _reader.RadiiChanged();
        }

        private static void ShowEnd(FloatingLabel end, ref int places, int? number, string separator, bool snap)
        {
            if (number.HasValue)
            {
                end.Show(number.Value, LabelNumber.Tenths, ref places, snap, separator);
            }
        }

        private void UpdateArrival(TripPrediction trip)
        {
            var seconds = trip.MeetingSeconds > 0 ? trip.MeetingSeconds : trip.Phase == TripPhase.Arrived ? 0 : -1;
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
                FitState();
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
                _flame.Word = _text.Get(trip.UntilBurn > 0 ? "hud.ignition" : "yard.burn");
                _flame.Show(seconds, LabelNumber.Seconds, ref _burnPlaces, _burnTime <= 0 || trip.Changed || trip.FastClock);
            }
            else
            {
                _burnPlaces = 0;
            }
            _burnTime = seconds;
            _reader.ArrivalChanged();
        }

        private void FitState(GeometryChangedEvent evt)
        {
            FitState();
        }

        // In its hollow it has the whole row, and wraps only if even small letters are too wide.
        private void FitState()
        {
            var frame = _hollow.resolvedStyle;
            var room = _arrivalRow.contentRect.width - frame.paddingLeft - frame.paddingRight;
            if (room > 0)
            {
                _hollow.EnableInClassList("wraps", !PanelHead.FitWords(_state, frame.fontSize, room));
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

        private void Place(float seconds = 0)
        {
            _center = _tracks.contentRect.center;
            // The padding of the plot is the room that the largest orbit leaves above and below.
            _extent = Mathf.Min(_tracks.contentRect.width, _tracks.contentRect.height) / 2;
            // Folding or covering the map leaves the signs as they were. Only a change in flight fades.
            if (!(_extent > 0))
            {
                _drawn = false;
                _scale = 0;
                _turnLabels.Pause();
                return;
            }
            _tracks.EnableInClassList("live", _drawn);
            _scale = _shape.High > 0 ? _extent / (float)math.max(_radius, _shape.High) : 0;
            _nearFace.Follow(_ends.Low.HasValue, seconds, !_drawn);
            _farFace.Follow(_ends.High.HasValue, seconds, !_drawn);
            _pe.EnableInClassList("shown", _ends.Low.HasValue);
            _ap.EnableInClassList("shown", _ends.High.HasValue);
            // Neither end is one of its own then, so the numbers stand there without their beads.
            _tracks.EnableInClassList("round", _ends.Round);
            if (_scale <= 0)
            {
                // Without an outer end there is nothing to draw to scale, only the one number.
                Centre(_pe, _nearFace.Amount);
                Centre(_ap, _farFace.Amount);
            }
            else
            {
                var (low, high) = MapApsis.Ends(_shape);
                PlaceEnd(_pe, ref _near, low, new float2(-1, 0), _far.Side, seconds, _nearFace.Amount);
                PlaceEnd(_ap, ref _far, high, new float2(1, 0), _near.Side, seconds, _farFace.Amount);
            }
            if (!_aside && (_nearFace.Moving || _farFace.Moving ||
                _scale > 0 && (_ends.Low.HasValue && _near.Moving || _ends.High.HasValue && _far.Moving)))
            {
                _turnLabels.Resume();
            }
            else
            {
                _turnLabels.Pause();
            }
        }

        private void TurnLabels()
        {
            if (!_panel.ClassListContains("open") || _aside)
            {
                _turnLabels.Pause();
                return;
            }
            Place(Time.unscaledDeltaTime);
            _tracks.MarkDirtyRepaint();
        }

        private void PlaceEnd(FloatingLabel end, ref MapApsis seat, float2 point, float2 level, int other, float seconds, float presence)
        {
            var bead = (float2)end.First.layout.size * 0.5f;
            if (!(bead.x > 0 && bead.y > 0) || presence <= 0)
            {
                end.PresentOnMap(0, 0, 1);
                return;
            }
            var half = _tracks.layout.height / 2;
            var halfWidth = _tracks.layout.width / 2;
            var tail = Mathf.Max(0, end.layout.width - 2 * bead.x);
            if (_ends.Round)
            {
                seat.Stay(level, half, _extent, bead, seconds, halfWidth, tail);
            }
            else
            {
                seat.Place(point * _scale, half, _extent, bead, other, seconds, halfWidth, tail);
            }
            end.Lean(seat.Side < 0);
            end.FoldTail(seat.Fold);
            end.Seat(_center + (Vector2)seat.Seat, seat.Seat.y);
            end.PresentOnMap(presence, seat.Opacity, _beat.Scale(end.First.Sign));
        }

        private void Centre(FloatingLabel end, float presence)
        {
            if (end.layout.width > 0)
            {
                end.Move(_center);
            }
            end.PresentOnMap(presence, 1, _beat.Scale(end.First.Sign));
        }

        private void Draw(MeshGenerationContext context)
        {
            if (_scale <= 0 || _colors == null || _exposure == null)
            {
                return;
            }
            _drawn = true;
            var pen = context.painter2D;
            if (!_ends.Round && _nearFace.Amount > 0)
            {
                DrawPoint(pen, _pe, _near, _nearFace.Amount);
            }
            if (!_ends.Round && _farFace.Amount > 0)
            {
                DrawPoint(pen, _ap, _far, _farFace.Amount);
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
            if (_trip.BeforeDeparture)
            {
                // The same ring as in space, with the flame in it, as here no label stands beside it.
                var departure = Project(_trip.Departure);
                var scale = _beat.Scale(LabelSign.Flame);
                Ring(pen, _colors, departure, scale);
                Dot(pen, departure, 2 * scale, _colors.Flame);
            }
            else if (_extent > RoomForChevrons)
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
                Direction(pen, _colors, here, Forward(_trip.ShipHeading), size);
                Direction(pen, _colors, there, Forward(_trip.TargetHeading), size);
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

        private void DrawPoint(Painter2D pen, FloatingLabel label, MapApsis point, float presence)
        {
            var opacity = presence * point.Opacity;
            if (opacity <= 0)
            {
                return;
            }
            var size = LabelPresence.Size(presence, UiMotion.Reduced);
            var mark = _center + (Vector2)point.Mark;
            label.Point(pen, _center + (Vector2)point.Seat, mark, _colors, size, opacity,
                _beat.Still && label.First.Sign == _beat.Sign, inkSize: size, dot: 0);
            Dot(pen, mark, 2 * size * _beat.Scale(label.First.Sign), _colors.Target * OrbitColors.Tint(opacity));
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
