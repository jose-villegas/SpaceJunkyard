using Shared.Localization;
using Shared.Odometer;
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
        private readonly NumberDrum _radii;
        private readonly NumberDrum _arrivalTime;
        private ILocalizer _text;
        private int _seconds = -1;
        private OrbitShape _shape;
        private OrbitExposure _exposure;
        private int _revision = -1;
        private bool _sunlit;
        private double _remaining;
        private Orbiter _arrival;
        private Orbiter _pocket;
        private float3 _ship;
        private bool _burning;
        private Vector2 _center;
        private float _scale;
        private OrbitColors _colors;

        internal OrbitMap(VisualElement panel)
        {
            _tracks = panel.Q("tracks");
            _radii = new NumberDrum(panel.Q<Label>("radii"));
            _arrivalTime = new NumberDrum(panel.Q<Label>("arrival-time"));
            _tracks.generateVisualContent += Draw;
        }

        public void Dispose()
        {
            _tracks.generateVisualContent -= Draw;
            _radii.Dispose();
            _arrivalTime.Dispose();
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
        }

        internal void Show(Orbiter ship, OrbitTransfer flight, Orbiter pocket, bool collecting,
            OrbitExposure exposure, bool sunlit)
        {
            if (ship.Radius <= 0)
            {
                return;
            }
            UpdateArrival(flight.Remaining, collecting);
            var position = ship.CalculateCurrentEllipticalPosition(default);
            var shape = exposure.Path;
            if (!_shape.SamePath(shape))
            {
                var direction = _shape.High > 0 ? (shape.Low + shape.High).CompareTo(_shape.Low + _shape.High) : 0;
                _shape = shape;
                _radii.Show(_text.Format("map.radii", "p", _shape.Low, "a", _shape.High), direction);
            }
            else if (_revision == exposure.Revision && _sunlit == sunlit &&
                _remaining == flight.Remaining && _arrival.Radius == flight.Arrival.Radius && _scale > 0 &&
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
            _tracks.MarkDirtyRepaint();
        }

        private void UpdateArrival(double remaining, bool collecting)
        {
            var seconds = remaining > 0 ? (int)math.ceil(remaining) : collecting ? 0 : -1;
            if (seconds != _seconds)
            {
                var direction = _seconds > 0 && seconds > 0 ? seconds.CompareTo(_seconds) : 0;
                _seconds = seconds;
                var message = seconds > 0
                    ? _text.Format("map.arrival", "m", seconds / 60, "s", seconds % 60)
                    : _text.Get(seconds == 0 ? "map.matched" : "hud.orbit");
                _arrivalTime.Show(message, direction);
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            _center = _tracks.contentRect.center;
            var extent = Mathf.Min(_center.x, _center.y) - 13;
            if (extent <= 0 || _shape.High <= 0 || _colors == null)
            {
                return;
            }
            _scale = extent / (float)math.max(_arrival.Radius, _shape.High);
            var pen = context.painter2D;
            // Smaller on the smallest map, or it would cover a low orbit.
            Disc(pen, _center, Mathf.Min(15, 0.45f * extent), _colors.Planet);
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
