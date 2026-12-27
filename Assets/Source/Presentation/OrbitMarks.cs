using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Marks are centred on the physical points even where the labels have had to move aside.
    internal static class OrbitMarks
    {
        internal static void Corners(Painter2D pen, OrbitColors colors, Vector2 center, float radius,
            Vector2 ship, float clearance, bool joined, bool berth)
        {
            var size = radius > 10 ? 2.2f : 1.4f;
            for (var i = 0; i < 4; i++)
            {
                var side = new Vector2((i & 1) == 0 ? 1 : -1, i < 2 ? 1 : -1);
                var corner = center + side * radius;
                var along = radius * 0.48f;
                if (!joined && (corner - ship).sqrMagnitude < (clearance + along) * (clearance + along))
                {
                    continue;
                }
                Line(pen, colors, size, corner - new Vector2(side.x * along, 0),
                    corner - new Vector2(0, side.y * along), corner);
            }
            if (berth && !joined && Vector2.Distance(center, ship) > clearance + 3)
            {
                Dot(pen, center, size, colors.Target);
            }
        }

        internal static void Pointer(Painter2D pen, OrbitColors colors, LabelPointer pointer)
        {
            var at = new Vector2(pointer.Point.X, pointer.Point.Y);
            var forward = new Vector2(pointer.Direction.X, pointer.Direction.Y);
            var across = new Vector2(-forward.y, forward.x);
            Line(pen, colors, 2.5f, at - forward * 3 - across * 7, at - forward * 3 + across * 7,
                at + forward * 5, pointer.Slashed ? at : null);
        }

        internal static void Direction(Painter2D pen, OrbitColors colors, Vector2 at, Vector2 forward, bool bar, float size)
        {
            var across = new Vector2(-forward.y, forward.x) * size;
            var back = bar ? at : at - forward * size;
            Line(pen, colors, size * 0.42f, back + across, back - across, bar ? null : at);
        }

        internal static void Dot(Painter2D pen, Vector2 center, float radius, Color color)
        {
            pen.fillColor = color;
            pen.BeginPath();
            pen.Arc(center, radius, 0, 360);
            pen.Fill();
        }

        internal static void Ring(Painter2D pen, OrbitColors colors, Vector2 center)
        {
            Dot(pen, center, 4, colors.Rim);
            for (var pass = 0; pass < 2; pass++)
            {
                pen.strokeColor = pass == 0 ? colors.Rim : colors.Target;
                pen.lineWidth = pass == 0 ? 3.5f : 1.5f;
                pen.BeginPath();
                pen.Arc(center, 4, 0, 360);
                pen.Stroke();
            }
        }

        // Painter2D can retain the first width at the caps and join when a path is stroked twice.
        private static void Line(Painter2D pen, OrbitColors colors, float width, Vector2 start, Vector2 end,
            Vector2? bend, Vector2? slash = null)
        {
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            for (var pass = 0; pass < 2; pass++)
            {
                pen.strokeColor = pass == 0 ? colors.Rim : colors.Target;
                pen.lineWidth = pass == 0 ? width + 2 : width;
                pen.BeginPath();
                pen.MoveTo(start);
                if (bend.HasValue)
                {
                    pen.LineTo(bend.Value);
                }
                pen.LineTo(end);
                if (slash.HasValue)
                {
                    pen.MoveTo(slash.Value + new Vector2(-7, 9));
                    pen.LineTo(slash.Value + new Vector2(7, -9));
                }
                pen.Stroke();
            }
        }
    }
}
