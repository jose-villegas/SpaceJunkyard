using Shared.Localization;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Keep the opposite apsis in view while the camera stays close to the engines.
    internal sealed class OrbitMap : System.IDisposable
    {
        private readonly VisualElement _tracks;
        private readonly VisualElement _arrivalRow;
        private readonly Label _state;
        private readonly FloatingLabel _clock;
        private readonly FloatingLabel _folded;
        private readonly FloatingLabel _low;
        private readonly FloatingLabel _high;
        private readonly FloatingLabel _pe;
        private readonly FloatingLabel _ap;
        private readonly MapReader _reader;
        private ILocalizer _text;
        private int _seconds = -1;
        private (bool Flying, double Radius, double Angle) _trip;
        private int _minutePlaces;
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
        private Orbiter _arrival;
        private Orbiter _pocket;
        private float3 _ship;
        private bool _burning;
        private Vector2 _center;
        private float _extent;
        private float _scale;
        private bool _drawn;
        private OrbitColors _colors;

        // The spoken forms keep the full names in the player's language.
        internal string ArrivalName => _seconds > 0
            ? _text.Format("map.arrival", "m", _seconds / 60, "s", _seconds % 60)
            : _state.text;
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
        internal string FoldedName => _seconds > 0 ? ArrivalName : "";

        internal OrbitMap(VisualElement panel)
        {
            _tracks = panel.Q("tracks");
            _arrivalRow = panel.Q("arrival");
            _state = panel.Q<Label>("arrival-time");
            _clock = new FloatingLabel(_arrivalRow, "map-clock", FloatingLabel.Timer, true);
            _folded = new FloatingLabel(panel.Q("orbit-toggle").Q(className: "closed-face"), "folded-clock", null, true);
            var radii = panel.Q("radii");
            _low = new FloatingLabel(radii, "pe-value", "Pe", true);
            _high = new FloatingLabel(radii, "ap-value", "Ap", true);
            _pe = new FloatingLabel(_tracks, "pe", "Pe");
            _ap = new FloatingLabel(_tracks, "ap", "Ap");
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
            _reader.Dispose();
            _pe.Dispose();
            _ap.Dispose();
            _low.Dispose();
            _high.Dispose();
            _clock.Dispose();
            _folded.Dispose();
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
            _shape = default;
            _reader.ArrivalChanged();
        }

        internal void ResetColumns()
        {
            _seconds = int.MinValue;
            _minutePlaces = _lowPlaces = _highPlaces = 0;
            _resizeRadii = true;
        }

        internal void RefreshReader()
        {
            _reader.Refresh();
        }

        internal void Folded(in OrbitTransfer flight, bool justFolded)
        {
            Follow(flight, _trip.Radius);
            var seconds = (int)math.ceil(math.max(0, flight.UntilArrival));
            if (seconds == _seconds && !justFolded)
            {
                return;
            }
            if (justFolded || _seconds <= 0 || seconds == 0)
            {
                _folded.EnableInClassList("flying", seconds > 0);
            }
            if (seconds > 0)
            {
                _folded.Show(seconds, LabelNumber.Seconds, ref _minutePlaces, justFolded || _seconds <= 0);
            }
            _seconds = seconds;
            _reader.ArrivalChanged();
        }

        internal void Show(Orbiter ship, OrbitTransfer flight, Orbiter pocket, bool collecting,
            OrbitExposure exposure, bool sunlit)
        {
            if (ship.Radius <= 0)
            {
                return;
            }
            Follow(flight, ship.Radius);
            UpdateArrival(flight.UntilArrival, collecting);
            var position = ship.CalculateCurrentEllipticalPosition(default);
            var shape = exposure.Path;
            var changed = _resizeRadii || !_shape.SamePath(shape) || _arrival.Radius != flight.Arrival.Radius ||
                _ends.Low != exposure.Ends.Low || _ends.High != exposure.Ends.High;
            if (!changed && _revision == exposure.Revision && _sunlit == sunlit &&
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
            _pocket = pocket;
            _arrival = flight.Arrival;
            _burning = flight.Burning;
            if (changed)
            {
                UpdateRadii(shape, exposure.Ends);
                Place();
            }
            _tracks.MarkDirtyRepaint();
        }

        private void Follow(in OrbitTransfer flight, double radius)
        {
            // Arrival is the fixed meeting point. The instantaneous ellipse changes throughout a burn.
            var trip = flight.Remaining > 0
                ? (true, flight.Arrival.Radius, flight.Arrival.CurrentAngle)
                : (false, radius, 0d);
            if (_trip != trip)
            {
                _trip = trip;
                ResetColumns();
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

        private void UpdateArrival(double remaining, bool collecting)
        {
            var seconds = remaining > 0 ? (int)math.ceil(remaining) : collecting ? 0 : -1;
            if (seconds == _seconds)
            {
                return;
            }
            var snap = _seconds <= 0;
            _seconds = seconds;
            if (snap || seconds <= 0)
            {
                _arrivalRow.EnableInClassList("flying", seconds > 0);
            }
            if (seconds > 0)
            {
                _clock.Show(seconds, LabelNumber.Seconds, ref _minutePlaces, snap);
            }
            else
            {
                _state.text = _text.Get(seconds == 0 ? "map.matched" : "hud.orbit");
            }
            _reader.ArrivalChanged();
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
            _scale = _shape.High > 0 ? _extent / (float)math.max(_arrival.Radius, _shape.High) : 0;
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
            Disc(pen, _center, Mathf.Min(15, 0.45f * _extent), _colors.Planet);
            if (_arrival.Radius > 0)
            {
                pen.strokeColor = _colors.Target;
                pen.lineWidth = 2;
                pen.BeginPath();
                pen.Arc(_center, (float)_arrival.Radius * _scale, 0, 360);
                pen.Stroke();
                var point = Project(_arrival.CalculateCurrentEllipticalPosition(default));
                pen.BeginPath();
                pen.MoveTo(point + Vector2.up * 6);
                pen.LineTo(point + Vector2.right * 6);
                pen.LineTo(point + Vector2.down * 6);
                pen.LineTo(point + Vector2.left * 6);
                pen.ClosePath();
                pen.fillColor = _colors.Target;
                pen.Fill();
            }
            DrawDashes(pen, true);
            DrawDashes(pen, false);
            if (_arrival.Radius > 0 && _pocket.Radius > 0)
            {
                var position = Project(_pocket.CalculateCurrentEllipticalPosition(default));
                Disc(pen, position, 7, _colors.Rim);
                Disc(pen, position, 5, _colors.Target);
            }
            Disc(pen, Project(_ship), 7, _burning ? _colors.Target : _sunlit ? _colors.Orbit : _colors.Shadow);
            Disc(pen, Project(_ship), 4, _colors.Ship);
        }

        private void DrawPoint(Painter2D pen, FloatingLabel label, MapApsis point)
        {
            var mark = _center + (Vector2)point.Mark;
            label.Point(pen, _center + (Vector2)point.Seat, mark, _colors);
            Disc(pen, mark, 2, _colors.Target);
        }

        private void DrawDashes(Painter2D pen, bool sunlit)
        {
            const int dashes = 44;
            var halfWidth = sunlit ? 0.31 : 0.20;
            pen.strokeColor = sunlit ? _colors.Orbit : _colors.Shadow;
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

        private static void Disc(Painter2D pen, Vector2 center, float radius, Color color)
        {
            pen.fillColor = color;
            pen.BeginPath();
            pen.Arc(center, radius, 0, 360);
            pen.Fill();
        }
    }
}
