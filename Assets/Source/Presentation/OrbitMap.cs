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
        private static readonly Color Current = new Color32(110, 239, 239, 255);
        private static readonly Color Target = new Color32(255, 193, 91, 255);
        private readonly VisualElement _tracks;
        private readonly Label _radii;
        private readonly Label _arrivalTime;
        private ILocalizer _text;
        private int _seconds = -1;
        private OrbitShape _shape;
        private Orbiter _arrival;
        private Orbiter _pocket;
        private float3 _ship;
        private bool _burning;
        private Vector2 _center;
        private float _scale;

        internal OrbitMap(VisualElement panel)
        {
            _tracks = panel.Q("tracks");
            _radii = panel.Q<Label>("radii");
            _arrivalTime = panel.Q<Label>("arrival-time");
            _tracks.generateVisualContent += Draw;
        }

        public void Dispose()
        {
            _tracks.generateVisualContent -= Draw;
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            _seconds = int.MinValue;
            _shape = default;
        }

        internal void Show(Orbiter ship, OrbitTransfer flight, Orbiter pocket, bool collecting)
        {
            if (ship.Radius <= 0)
            {
                return;
            }
            UpdateArrival(flight.Remaining, collecting);
            var position = ship.CalculateCurrentEllipticalPosition(default);
            var shape = flight.Remaining > 0 ? flight.Shape : new OrbitShape(ship.Radius);
            if (!_shape.SamePath(shape))
            {
                _shape = shape;
                _radii.text = _text.Format("map.radii", "p", _shape.Low, "a", _shape.High);
            }
            else if (flight.Remaining <= 0 && _arrival.Radius == 0 && _scale > 0 &&
                math.distancesq(position, _ship) * _scale * _scale < 0.0625f)
            {
                // Skip subpixel motion on a circular orbit.
                return;
            }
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
                _seconds = seconds;
                _arrivalTime.text = seconds > 0
                    ? _text.Format("map.arrival", "m", seconds / 60, "s", seconds % 60)
                    : _text.Get(seconds == 0 ? "map.matched" : "hud.orbit");
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            _center = _tracks.contentRect.center;
            var extent = Mathf.Min(_center.x, _center.y) - 13;
            if (extent <= 0 || _shape.High <= 0)
            {
                return;
            }
            _scale = extent / (float)math.max(_arrival.Radius, _shape.High);
            var pen = context.painter2D;
            Disc(pen, _center, 15, new Color32(65, 125, 195, 255));
            if (_arrival.Radius > 0)
            {
                pen.strokeColor = Target;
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
                pen.fillColor = Target;
                pen.Fill();
            }
            pen.strokeColor = Current;
            pen.lineWidth = 3;
            pen.BeginPath();
            const int dashes = 44;
            for (var i = 0; i < dashes; i++)
            {
                pen.MoveTo(Project(_shape.Point(2 * math.PI_DBL * i / dashes)));
                pen.LineTo(Project(_shape.Point(2 * math.PI_DBL * (i + 0.62) / dashes)));
            }
            pen.Stroke();
            if (_arrival.Radius > 0 && _pocket.Radius > 0)
            {
                var position = Project(_pocket.CalculateCurrentEllipticalPosition(default));
                Disc(pen, position, 7, new Color32(12, 17, 43, 255));
                Disc(pen, position, 5, Target);
            }
            Disc(pen, Project(_ship), 7, _burning ? Target : Current);
            Disc(pen, Project(_ship), 4, Color.white);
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
