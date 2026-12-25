using System;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Finds room for the name of the selected part: next to the part, not on it. All in points of the panel, with y down.
    internal static class YardTag
    {
        // Between the name and whatever it stands next to.
        internal const float Gap = 6;

        // The middle of the name. It stands above the part, or else to its side, or else below. The arrows leave it only the
        // sides of the one that points up. Rings have the part inside, so there it stands outside of them.
        internal static Vector2 Place(Vector2 size, Rect part, Rect bench, Vector2 handles, float arrow, float ring)
        {
            var half = size / 2 + Vector2.one * Gap;
            var room = Rect.MinMaxRect(bench.xMin + half.x, bench.yMin + half.y, bench.xMax - half.x, bench.yMax - half.y);
            var taken = part;
            var reach = Mathf.Max(arrow, ring);
            if (reach > 0)
            {
                taken = Rect.MinMaxRect(Mathf.Min(part.xMin, handles.x - reach), Mathf.Min(part.yMin, handles.y - ring),
                    Mathf.Max(part.xMax, handles.x + reach), Mathf.Max(part.yMax, handles.y + ring));
            }
            var above = taken.yMin - half.y;
            var level = Mathf.Max(part.yMin + size.y / 2, room.yMin);
            var middle = Mathf.Clamp(part.center.x, room.xMin, room.xMax);
            Span<Vector2> spots = stackalloc Vector2[5];
            var count = 0;
            if (arrow > 0)
            {
                spots[count++] = new Vector2(handles.x + arrow + half.x, above);
                spots[count++] = new Vector2(handles.x - arrow - half.x, above);
            }
            else
            {
                spots[count++] = new Vector2(ring > 0 ? Mathf.Clamp(handles.x, room.xMin, room.xMax) : middle, above);
            }
            var side = part;
            if (ring > 0)
            {
                // The corner beside the top of the rings, as close as the round leaves room.
                level = Mathf.Max(handles.y - ring + size.y / 2, room.yMin);
                var down = handles.y - level - half.y;
                var across = down > 0 ? Mathf.Sqrt(Mathf.Max(ring * ring - down * down, 0)) : ring;
                side = Rect.MinMaxRect(handles.x - across, part.yMin, handles.x + across, part.yMax);
            }
            else if (arrow > 0)
            {
                side = taken;
            }
            spots[count++] = new Vector2(side.xMax + half.x, level);
            spots[count++] = new Vector2(side.xMin - half.x, level);
            if (arrow <= 0)
            {
                // Arrows point down there.
                spots[count++] = new Vector2(spots[0].x, taken.yMax + half.y);
            }
            for (var i = 0; i < count; i++)
            {
                var spot = spots[i];
                if (spot.x >= room.xMin && spot.x <= room.xMax && spot.y >= room.yMin && spot.y <= room.yMax &&
                    !new Rect(spot - size / 2, size).Overlaps(part))
                {
                    return spot;
                }
            }
            // No room anywhere, as with a part as big as the bench. Then it stays in sight.
            return new Vector2(Mathf.Clamp(spots[0].x, room.xMin, room.xMax), Mathf.Clamp(above, room.yMin, room.yMax));
        }
    }
}