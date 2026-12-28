using System.Collections.Generic;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Lines around things on the bench, cut into dashes, which the painter of the panels does not do.
    internal static class DashedLine
    {
        // The corners around something that reaches this far in each direction. The directions go once around in equal steps,
        // from the right and by way of up.
        internal static void Around(IReadOnlyList<float> reach, List<Vector2> corners)
        {
            corners.Clear();
            var step = 2 * Mathf.PI / reach.Count;
            for (var i = 0; i < reach.Count; i++)
            {
                var (here, next) = (reach[i], reach[(i + 1) % reach.Count]);
                var (from, to) = (i * step, (i + 1) * step);
                corners.Add(new Vector2(here * Mathf.Sin(to) - next * Mathf.Sin(from),
                    next * Mathf.Cos(from) - here * Mathf.Cos(to)) / Mathf.Sin(step));
            }
        }

        // The points of all dashes in a row, and where each of them ends. They stretch a little, so that the last one meets the
        // first in step.
        internal static void Cut(IReadOnlyList<Vector2> ring, float dash, float gap, List<Vector2> points, List<int> ends)
        {
            points.Clear();
            ends.Clear();
            var length = 0f;
            for (var i = 0; i < ring.Count; i++)
            {
                length += Vector2.Distance(ring[i], ring[(i + 1) % ring.Count]);
            }
            if (!(length > dash + gap))
            {
                return;
            }
            var count = 2 * Mathf.Max(1, Mathf.RoundToInt(length / (dash + gap)));
            var stretch = length / (count / 2 * (dash + gap));
            var (done, left) = (0, dash * stretch);
            points.Add(ring[0]);
            for (var i = 0; i < ring.Count && done < count; i++)
            {
                var (from, to) = (ring[i], ring[(i + 1) % ring.Count]);
                var way = Vector2.Distance(from, to);
                var at = 0f;
                // The last gap ends where the line began, whatever rounding says.
                while (way - at > left && done < count - 1)
                {
                    at += left;
                    points.Add(Vector2.Lerp(from, to, at / way));
                    if (done % 2 == 0)
                    {
                        ends.Add(points.Count);
                    }
                    done++;
                    left = (done % 2 == 0 ? dash : gap) * stretch;
                }
                left -= way - at;
                if (done % 2 == 0)
                {
                    points.Add(to);
                }
            }
        }
    }
}
