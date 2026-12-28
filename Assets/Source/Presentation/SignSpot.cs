using System;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Finds room for the sign of a part that may not stay where it is: above it, or else to its left, its right or below. It
    // keeps its side for as long as that has room, so it does not jump about. All in points of the panel, with y down.
    internal struct SignSpot
    {
        // The plate, as in Shipyard.uss.
        internal const float Size = 34;
        // Between the plate and the part, an edge, and the middle of the finger.
        private const float Gap = 6;
        private const float Edge = 4;
        private const float Finger = 24;

        private int _side;

        // The middle of the plate.
        internal Vector2 Follow(Rect part, Rect bench, Rect taken, Vector2 finger)
        {
            const float half = Size / 2;
            const float away = Gap + half;
            var center = part.center;
            Span<Vector2> spots = stackalloc[]
            {
                new Vector2(center.x, part.yMin - away), new Vector2(part.xMin - away, center.y),
                new Vector2(part.xMax + away, center.y), new Vector2(center.x, part.yMax + away)
            };
            var room = Rect.MinMaxRect(bench.xMin + Edge + half, bench.yMin + Edge + half, bench.xMax - Edge - half,
                bench.yMax - Edge - half);
            for (var i = -1; i < spots.Length; i++)
            {
                var side = i < 0 ? _side : i;
                if (Fits(spots[side], room, taken, finger))
                {
                    _side = side;
                    return spots[side];
                }
            }
            // No side has room, so it goes as near to the top as the bench lets it.
            _side = 0;
            return new Vector2(Mathf.Clamp(spots[0].x, room.xMin, Mathf.Max(room.xMin, room.xMax)),
                Mathf.Clamp(spots[0].y, room.yMin, Mathf.Max(room.yMin, room.yMax)));
        }

        private static bool Fits(Vector2 spot, Rect room, Rect taken, Vector2 finger)
        {
            var plate = new Rect(spot - Vector2.one * (Size / 2), Vector2.one * Size);
            return spot.x >= room.xMin && spot.x <= room.xMax && spot.y >= room.yMin && spot.y <= room.yMax &&
                !plate.Overlaps(taken) && Vector2.Distance(spot, finger) >= Finger + Size / 2;
        }
    }
}
