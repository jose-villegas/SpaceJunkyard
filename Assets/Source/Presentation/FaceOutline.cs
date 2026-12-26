using System.Collections.Generic;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // The edge of a surface as points, clockwise on the screen, each with the direction straight out of it. Light and shadow of a
    // skin follow it, whatever the shape.
    internal static class FaceOutline
    {
        internal readonly struct Point
        {
            internal readonly Vector2 At;
            internal readonly Vector2 Out;

            internal Point(Vector2 at, Vector2 way)
            {
                (At, Out) = (at, way);
            }
        }

        // Each round corner is this many straight pieces.
        internal const int CornerSteps = 6;
        // The inward corner between the tray and its tab.
        private const float MostInward = 11;

        // Corners clockwise from the upper left. One that does not fit is as round as the surface allows.
        internal static void Box(List<Point> line, Vector2 size, Vector4 corners)
        {
            line.Clear();
            var most = Mathf.Min(size.x, size.y) / 2;
            var (a, b, c, d) = (Mathf.Min(most, corners.x), Mathf.Min(most, corners.y), Mathf.Min(most, corners.z), Mathf.Min(most, corners.w));
            Corner(line, new Vector2(a, a), a, 180);
            Corner(line, new Vector2(size.x - b, b), b, 270);
            Corner(line, new Vector2(size.x - c, size.y - c), c, 0);
            Corner(line, new Vector2(d, size.y - d), d, 90);
        }

        // A box with a tab at its upper right, as one piece.
        internal static void Tray(List<Point> line, Vector2 size, Vector2 tab, float corner)
        {
            var right = size.x + tab.x;
            var round = Mathf.Min(corner, size.y / 2);
            var bottom = Mathf.Min(tab.y, size.y);
            var inward = Mathf.Min(MostInward, Mathf.Min(tab.x - round, (size.y - bottom) / 2));
            if (inward <= 0)
            {
                Box(line, new Vector2(right, size.y), new Vector4(round, round, round, round));
                return;
            }
            line.Clear();
            Corner(line, new Vector2(round, round), round, 180);
            Corner(line, new Vector2(right - round, round), round, 270);
            Corner(line, new Vector2(right - round, bottom - round), round, 0);
            for (var i = 0; i <= CornerSteps; i++)
            {
                var way = Way(270 - 90f * i / CornerSteps);
                line.Add(new Point(new Vector2(size.x + inward, bottom + inward) + inward * way, -way));
            }
            var low = Mathf.Min(round, size.y - bottom - inward);
            Corner(line, new Vector2(size.x - low, size.y - low), low, 0);
            Corner(line, new Vector2(round, size.y - round), round, 90);
        }

        private static void Corner(List<Point> line, Vector2 middle, float radius, float from)
        {
            for (var i = 0; i <= CornerSteps; i++)
            {
                var way = Way(from + 90f * i / CornerSteps);
                line.Add(new Point(middle + radius * way, way));
            }
        }

        // Clockwise from the right, as y goes down.
        private static Vector2 Way(float degrees)
        {
            return new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
        }
    }
}
