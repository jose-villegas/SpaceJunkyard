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
        internal const float InkWidth = 1.2f;
        private const float HighlightWidth = 1.5f;
        private const float TipHalfWidth = 8.2f;
        private const float BendDistance = 11;
        private const float BendWidth = 3.4f;
        private const float ShadeSpread = 1.5f;

        internal static void Draw(Painter2D pen, Vector2 centre, Vector2 mark, OrbitColors colors, Color face,
            float scale = 1, float opacity = 1, bool strong = false, bool pin = false, float inkSize = 1)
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
            if (distance > reach)
            {
                // Overlap under the opaque tip so its smoothed edge cannot leave a seam.
                Leader(pen, centre, mark, colors.Rim * tint, face * tint, strong, inkSize);
            }
            Tip(pen, centre, direction, side, end, scale, colors.BeadTip * tint, 0);
        }

        private static void Leader(Painter2D pen, Vector2 start, Vector2 mark, Color rim, Color face, bool strong, float scale)
        {
            for (var pass = 0; pass < 2; pass++)
            {
                pen.lineWidth = ((pass == 0 ? RimWidth : InkWidth) + (strong ? HighlightWidth : 0)) * scale;
                pen.strokeColor = pass == 0 ? rim : face;
                pen.BeginPath();
                pen.MoveTo(start);
                pen.LineTo(mark);
                pen.Stroke();
            }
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
