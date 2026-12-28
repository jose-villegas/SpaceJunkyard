using System.Collections.Generic;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    // The surface of a cube, cut into squares and blown up to a ball. Sides share the points on their edges, so the ball has no
    // gaps.
    internal static class PlanetGrid
    {
        internal static (float3[] Directions, int4[] Squares) Make(int cells)
        {
            var found = new Dictionary<int3, int>();
            var directions = new List<float3>();
            var squares = new List<int4>();
            for (var side = 0; side < 6; side++)
            {
                var axis = side / 2;
                for (var i = 0; i < cells * cells; i++)
                {
                    var corner = new int2(i % cells, i / cells);
                    var square = new int4(Point(corner), Point(corner + new int2(1, 0)), Point(corner + 1), Point(corner + new int2(0, 1)));
                    // Seen from outside, one after the other as the front of a triangle has them.
                    squares.Add(side % 2 == 0 ? square.wzyx : square);
                }

                int Point(int2 at)
                {
                    var point = new int3 { [axis] = side % 2 * cells, [(axis + 1) % 3] = at.x, [(axis + 2) % 3] = at.y };
                    if (!found.TryGetValue(point, out var index))
                    {
                        index = directions.Count;
                        found.Add(point, index);
                        directions.Add(math.normalize(Even((float3)(2 * point - cells) / cells)));
                    }
                    return index;
                }
            }
            return (directions.ToArray(), squares.ToArray());
        }

        // Moves points apart in the middle of a side, where a ball has more room. Nearly a tangent, from -1 to 1.
        private static float3 Even(float3 at)
        {
            var square = at * at;
            return at * (0.7853982f + square * (0.161491f + square * 0.0531108f));
        }

        // The middle of a texel of a cube map, as graphics cards count sides, columns and rows.
        internal static float3 Texel(int side, int column, int row, int size)
        {
            var x = (2 * column + 1f) / size - 1;
            var y = 1 - (2 * row + 1f) / size;
            return math.normalize(side switch
            {
                0 => new float3(1, y, -x),
                1 => new float3(-1, y, x),
                2 => new float3(x, 1, -y),
                3 => new float3(x, -1, y),
                4 => new float3(x, y, 1),
                _ => new float3(-x, y, -1)
            });
        }
    }
}
