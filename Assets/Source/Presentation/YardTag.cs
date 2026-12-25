using System;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Finds room for the name of the selected part: next to the part, not on it. All in points of the panel, with y down.
    internal static class YardTag
    {
        // Between the name and whatever it stands next to.
        private const float Gap = 6;

        // The middle of the name. It stands above the part, or else to its side, or else below, or in a corner of the bench.
        // The arrows leave it only the sides of the one that points up. Rings have the part inside, so there it stands
        // outside of them. The button is on the bench too. Where all of that is taken, the name covers as little as it can.
        internal static Vector2 Place(Vector2 size, Rect part, Rect bench, Rect button, Vector2 handles, float arrow, float ring)
        {
            var half = size / 2 + Vector2.one * Gap;
            var low = bench.min + half;
            var high = Vector2.Max(bench.max - half, low);
            Span<Vector2> spots = stackalloc Vector2[8];
            var count = 0;
            if (arrow > 0)
            {
                var right = handles.x + arrow + half.x;
                var left = handles.x - arrow - half.x;
                // Seen level, another arrow points straight to the side.
                var clear = handles.y - arrow - half.y;
                var above = Mathf.Min(part.yMin - half.y, clear);
                var beside = Mathf.Min(part.yMin, clear);
                spots[count++] = new Vector2(right, above);
                spots[count++] = new Vector2(left, above);
                spots[count++] = new Vector2(Mathf.Max(right, part.xMax + half.x), beside);
                spots[count++] = new Vector2(Mathf.Min(left, part.xMin - half.x), beside);
            }
            else
            {
                var taken = ring > 0 ? new Rect(handles - Vector2.one * ring, Vector2.one * (2 * ring)) : part;
                spots[count++] = new Vector2(taken.center.x, taken.yMin - half.y);
                spots[count++] = new Vector2(taken.xMax + half.x, taken.yMin + size.y / 2);
                spots[count++] = new Vector2(taken.xMin - half.x, taken.yMin + size.y / 2);
                spots[count++] = new Vector2(taken.center.x, taken.yMax + half.y);
                spots[count++] = new Vector2(high.x, high.y);
                spots[count++] = new Vector2(low.x, high.y);
            }
            // Arrows point down to the lower corners.
            spots[count++] = new Vector2(high.x, low.y);
            spots[count++] = new Vector2(low.x, low.y);
            var best = low;
            var least = float.MaxValue;
            for (var i = 0; i < count; i++)
            {
                var spot = Vector2.Max(low, Vector2.Min(high, spots[i]));
                var name = new Rect(spot - size / 2, size);
                var covered = Shared(name, part) + Shared(name, button);
                if (arrow > 0)
                {
                    covered += Shared(name, Rect.MinMaxRect(handles.x - arrow, bench.yMin, handles.x + arrow, handles.y));
                }
                var closest = Vector2.Max(name.min, Vector2.Min(name.max, handles));
                covered += Mathf.Max(ring - Vector2.Distance(closest, handles), 0) * size.x;
                if (covered < least)
                {
                    (best, least) = (spot, covered);
                }
            }
            return best;
        }

        // The area that two of them have in common.
        private static float Shared(Rect a, Rect b)
        {
            return Mathf.Max(Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), 0) *
                Mathf.Max(Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin), 0);
        }
    }
}