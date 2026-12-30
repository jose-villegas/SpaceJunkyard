using SpaceJunkyard.Presentation.Labels;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal static class LabelPointerInk
    {
        private const int ShadeLayers = 3;
        private const float ShadeDivisor = 5;
        private const float RimWidth = 4.4f;
        private const float InkWidth = 1.2f;
        private const float HighlightWidth = 1.5f;
        // Smaller than the marks of Pe and Ap, and with the same rim as the line.
        internal const float DotRadius = 1.6f;
        private const float TipHalfWidth = 8.2f;
        private const float BendDistance = 11;
        private const float BendWidth = 3.4f;
        private const float ShadeSpread = 1.5f;

        internal static void Draw(Painter2D pen, Vector2 centre, Vector2 mark, OrbitColors colors, Color face,
            float scale = 1, float opacity = 1, bool strong = false, bool pin = false, float inkSize = 1, bool dot = true)
        {
            var delta = mark - centre;
            var distance = delta.magnitude;
            if (!(distance > 0 && scale > 0 && opacity > 0))
            {
                return;
            }
            var direction = delta / distance;
            var side = new Vector2(-direction.y, direction.x);
            var reach = (pin ? LabelCircle.Pin : LabelCircle.Tip) * scale;
            var end = centre + direction * Mathf.Min(distance, reach);
            var tint = OrbitColors.Tint(opacity);
            // Painter2D has no blur. Widen the silhouette in three increasingly faint layers.
            for (var layer = ShadeLayers; layer > 0; layer--)
            {
                var shade = colors.BeadShadow;
                shade.a *= opacity * (ShadeLayers + 1 - layer) / ShadeDivisor;
                Tip(pen, centre, direction, side, end, scale, shade, layer * inkSize);
            }
            if (dot || distance > reach)
            {
                // Overlap under the opaque tip so its smoothed edge cannot leave a seam.
                var more = strong ? HighlightWidth : 0;
                var ink = (InkWidth + more) / 2;
                var rim = (RimWidth + more) / 2;
                var round = dot ? DotRadius + more / 2 : 0;
                Leader(pen, centre, mark, direction, rim * inkSize, (round + rim - ink) * inkSize, dot, colors.Rim * tint);
                Leader(pen, centre, mark, direction, ink * inkSize, round * inkSize, dot, face * tint);
            }
            Tip(pen, centre, direction, side, end, scale, colors.BeadTip * tint, 0);
        }

        // Line and dot are one outline. Drawn one over the other, they would show where they meet while the label fades.
        private static void Leader(Painter2D pen, Vector2 start, Vector2 mark, Vector2 direction, float half, float radius,
            bool dot, Color color)
        {
            const int segments = 16;
            var side = new Vector2(-direction.y, direction.x);
            pen.BeginPath();
            pen.MoveTo(start + side * half);
            if (dot)
            {
                // From where the edge of the line meets the dot, around its far side.
                var open = Mathf.Asin(half / radius);
                for (var i = 0; i <= segments; i++)
                {
                    var angle = Mathf.Lerp(open, 2 * Mathf.PI - open, (float)i / segments);
                    pen.LineTo(mark - direction * (Mathf.Cos(angle) * radius) + side * (Mathf.Sin(angle) * radius));
                }
            }
            else
            {
                pen.LineTo(mark + side * half);
                pen.LineTo(mark - side * half);
            }
            pen.LineTo(start - side * half);
            pen.ClosePath();
            pen.fillColor = color;
            pen.Fill();
        }

        private static void Tip(Painter2D pen, Vector2 centre, Vector2 direction, Vector2 side, Vector2 end,
            float scale, Color color, float spread)
        {
            var foot = side * (TipHalfWidth * scale + spread);
            var bend = centre + direction * (BendDistance * scale);
            var curve = side * (BendWidth * scale + spread * ShadeSpread);
            var point = end + direction * spread;
            pen.BeginPath();
            pen.MoveTo(centre + foot);
            TipEdge(pen, centre + foot, bend + curve, point);
            TipEdge(pen, point, bend - curve, centre - foot);
            pen.ClosePath();
            pen.fillColor = color;
            pen.Fill();
        }

        // Painter2D can fill a pair of quadratic curves all the way to (0, 0).
        // Six straight segments keep even a short, steep tip within a tenth of a point.
        private static void TipEdge(Painter2D pen, Vector2 start, Vector2 control, Vector2 end)
        {
            const int segments = 6;
            for (var i = 1; i < segments; i++)
            {
                var t = (float)i / segments;
                var u = 1 - t;
                pen.LineTo(start * (u * u) + control * (2 * u * t) + end * (t * t));
            }
            pen.LineTo(end);
        }

    }
}
