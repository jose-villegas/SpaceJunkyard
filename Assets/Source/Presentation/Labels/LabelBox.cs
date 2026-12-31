using System;
using System.Numerics;

namespace SpaceJunkyard.Presentation.Labels
{
    internal readonly struct LabelBox
    {
        private static readonly Vector2[] Sides =
        {
            new(1, 0), new(-1, 0), new(0, -1), new(0, 1),
            new(1, -1), new(-1, -1), new(1, 1), new(-1, 1)
        };

        internal readonly Vector2 Center;
        internal readonly Vector2 Half;

        internal static ReadOnlySpan<Vector2> Around => Sides;

        internal LabelBox(Vector2 center, Vector2 size)
        {
            Center = center;
            Half = size / 2;
        }

        internal bool Same(LabelBox other) => Center == other.Center && Half == other.Half;

        internal bool Overlaps(LabelBox other, float gap = 0)
        {
            var space = Vector2.Abs(Center - other.Center) - Half - other.Half;
            return space.X < gap && space.Y < gap;
        }

        internal bool Fits(LabelBox other)
        {
            var reach = Vector2.Abs(Center - other.Center) + other.Half;
            return reach.X <= Half.X && reach.Y <= Half.Y;
        }

        internal bool Crosses(Vector2 start, Vector2 end, float gap)
        {
            // Separate on either box axis, then the segment's normal. This also handles a point.
            var half = (end - start) * 0.5f;
            var delta = Vector2.Abs(start + half - Center);
            var radius = Half + new Vector2(gap);
            if (delta.X > radius.X + Math.Abs(half.X) || delta.Y > radius.Y + Math.Abs(half.Y))
            {
                return false;
            }
            var normal = new Vector2(-half.Y, half.X);
            return Math.Abs(Vector2.Dot(start - Center, normal)) <= Vector2.Dot(radius, Vector2.Abs(normal));
        }
    }
}
