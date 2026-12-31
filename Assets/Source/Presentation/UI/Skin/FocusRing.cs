using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // The stroke is centered between two parallel offsets of the clay, without changing the element's layout.
    internal static class FocusRing
    {
        internal const float Gap = 2;
        internal const float Width = 2.5f;
        internal static readonly CustomStyleProperty<Color> Ink = new("--focus-ring");

        internal static void Draw(Painter2D painter, Vector2 size, Vector4 corners, Color ink, float width = Width)
        {
            painter.strokeColor = ink;
            painter.lineWidth = width;
            Outline(painter, size, corners, Gap + width / 2);
            painter.Stroke();
        }

        internal static (Rect Bounds, Vector4 Corners) Parallel(Vector2 size, Vector4 corners, float offset)
        {
            return (Rect.MinMaxRect(-offset, -offset, size.x + offset, size.y + offset), corners + Vector4.one * offset);
        }

        internal static void Outline(Painter2D painter, Vector2 size, Vector4 corners, float offset = 0)
        {
            var (bounds, round) = Parallel(size, corners, offset);
            var (left, top, right, bottom) = (bounds.xMin, bounds.yMin, bounds.xMax, bounds.yMax);
            painter.BeginPath();
            painter.MoveTo(new Vector2(left + round.x, top));
            painter.ArcTo(new Vector2(right, top), new Vector2(right, bottom), round.y);
            painter.ArcTo(new Vector2(right, bottom), new Vector2(left, bottom), round.z);
            painter.ArcTo(new Vector2(left, bottom), new Vector2(left, top), round.w);
            painter.ArcTo(new Vector2(left, top), new Vector2(right, top), round.x);
            painter.ClosePath();
        }
    }
}
