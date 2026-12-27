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
            pen.lineJoin = LineJoin.Round;
            pen.lineCap = LineCap.Round;
            // Rebuild both strokes so the first cap does not keep the rim's width.
            DrawCorners(pen, center, radius, ship, clearance, joined, colors.Rim, size + 2);
            DrawCorners(pen, center, radius, ship, clearance, joined, colors.Target, size);
            if (berth && !joined && Vector2.Distance(center, ship) > clearance + 3)
            {
                Dot(pen, center, size, colors.Target);
            }
        }

        private static void DrawCorners(Painter2D pen, Vector2 center, float radius, Vector2 ship, float clearance,
            bool joined, Color color, float width)
        {
            pen.strokeColor = color;
            pen.lineWidth = width;
            for (var i = 0; i < 4; i++)
            {
                var side = new Vector2((i & 1) == 0 ? 1 : -1, i < 2 ? 1 : -1);
                var corner = center + side * radius;
                var along = radius * 0.48f;
                if (!joined && (corner - ship).sqrMagnitude < (clearance + along) * (clearance + along))
                {
                    continue;
                }
                pen.BeginPath();
                pen.MoveTo(corner - new Vector2(side.x * along, 0));
                pen.LineTo(corner);
                pen.LineTo(corner - new Vector2(0, side.y * along));
                pen.Stroke();
            }
        }

        internal static void Pointer(Painter2D pen, OrbitColors colors, LabelPointer pointer)
        {
            var at = new Vector2(pointer.Point.X, pointer.Point.Y);
            var forward = new Vector2(pointer.Direction.X, pointer.Direction.Y);
            var across = new Vector2(-forward.y, forward.x);
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.BeginPath();
            pen.MoveTo(at - forward * 3 - across * 7);
            pen.LineTo(at + forward * 5);
            pen.LineTo(at - forward * 3 + across * 7);
            if (pointer.Slashed)
            {
                pen.MoveTo(at + new Vector2(-7, 9));
                pen.LineTo(at + new Vector2(7, -9));
            }
            Stroke(pen, colors, 2.5f);
        }

        internal static void Direction(Painter2D pen, OrbitColors colors, Vector2 at, Vector2 forward, bool bar, float size)
        {
            var across = new Vector2(-forward.y, forward.x) * size;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.BeginPath();
            var back = bar ? at : at - forward * size;
            pen.MoveTo(back + across);
            if (!bar)
            {
                pen.LineTo(at);
            }
            pen.LineTo(back - across);
            Stroke(pen, colors, size * 0.42f);
        }

        internal static void Dot(Painter2D pen, Vector2 center, float radius, Color color)
        {
            pen.fillColor = color;
            pen.BeginPath();
            pen.Arc(center, radius, 0, 360);
            pen.Fill();
        }

        internal static void Stroke(Painter2D pen, OrbitColors colors, float width)
        {
            pen.strokeColor = colors.Rim;
            pen.lineWidth = width + 2;
            pen.Stroke();
            pen.strokeColor = colors.Target;
            pen.lineWidth = width;
            pen.Stroke();
        }
    }
}
