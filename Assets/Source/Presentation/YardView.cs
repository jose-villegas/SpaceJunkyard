using System;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // The sums behind looking around in the yard. A view is where a camera would be if the ship stood still. The ship
    // turns instead, so that the camera, the lamps and all else in the yard can.
    internal static class YardView
    {
        // Straight up or down, a turn would no longer tell left from right.
        internal const float Steepest = 88;
        // Closer to level than this, the bench is seen too much from its edge to drag along it.
        internal const float Shallow = 20;

        // Where the ship stands so that this camera sees it as the view does.
        internal static Pose Ship(Pose camera, Pose view)
        {
            var turn = camera.rotation * Quaternion.Inverse(view.rotation);
            return new Pose(camera.position - turn * view.position, turn);
        }

        internal static bool IsShallow(Vector3 forward)
        {
            return Mathf.Abs(forward.y) < Mathf.Sin(Shallow * Mathf.Deg2Rad) - 1e-4f;
        }

        // What a drag moves a part along: level from above and below, and upright from the side, turned to the viewer.
        internal static Plane DragPlane(Quaternion view, Vector3 part)
        {
            var forward = view * Vector3.forward;
            return new Plane(IsShallow(forward) ? new Vector3(forward.x, 0, forward.z).normalized : Vector3.up, part);
        }

        internal static Vector3 PointAt(Ray ray, Plane plane)
        {
            // Unlike Plane.Raycast, also behind the start of the ray.
            return ray.GetPoint(-plane.GetDistanceToPoint(ray.origin) / Vector3.Dot(plane.normal, ray.direction));
        }

        // The point to look at and turn around. The middle of the view stays above the area: on the bench where the view
        // meets that well, and the closer to level, the more of the area's height counts too. Moving the point along the
        // line of sight does not show.
        internal static Vector3 Keep(Vector3 point, Quaternion view, Vector3 middle, Vector3 reach)
        {
            var forward = view * Vector3.forward;
            reach.y *= Mathf.Clamp01(1 - Mathf.Abs(forward.y) / Mathf.Sin(Shallow * Mathf.Deg2Rad));
            var seen = Quaternion.Inverse(view) * (point - middle);
            Vector3 kept = Within(seen, view, reach);
            if (IsShallow(forward))
            {
                var most = Vector3.Dot(new Vector3(Mathf.Abs(forward.x), Mathf.Abs(forward.y), Mathf.Abs(forward.z)), reach);
                kept.z = Mathf.Clamp(seen.z, -most, most);
            }
            else
            {
                kept.z = -(view * kept).y / forward.y;
            }
            kept = middle + view * kept;
            // Rounding must not move a view at rest.
            return (kept - point).sqrMagnitude < 1e-10f ? point : kept;
        }

        // Half the view's height goes from one size to another, and what shows this far from the point, for a size of one, stays
        // where it is on the screen.
        internal static Vector3 Zoom(Vector3 point, Vector3 across, float from, float to)
        {
            return point + (from - to) * across;
        }

        // How much of the area the view may look at, zoomed out this far of the way. Beyond half of it that closes in on the
        // middle, evenly.
        internal static float Roam(float zoomedOut)
        {
            return Mathf.Clamp01(2 - 2 * zoomedOut);
        }

        // The closest point to this one on the outline of a box around the middle, or the point itself inside of it.
        private static Vector2 Within(Vector2 point, Quaternion view, Vector3 reach)
        {
            var back = Quaternion.Inverse(view);
            Span<Vector2> sides = stackalloc Vector2[3];
            for (var i = 0; i < 3; i++)
            {
                sides[i] = back * YardGizmo.Axes[i] * reach[i];
            }
            var outside = point.magnitude > sides[0].magnitude + sides[1].magnitude + sides[2].magnitude;
            foreach (var side in sides)
            {
                var most = 0f;
                foreach (var other in sides)
                {
                    most += Mathf.Abs(Cross(side, other));
                }
                outside |= Mathf.Abs(Cross(side, point)) > most;
            }
            if (!outside)
            {
                return point;
            }
            // The outline is made of edges of the box, and its other edges are all inside.
            var best = Vector2.zero;
            var least = float.MaxValue;
            for (var i = 0; i < 12; i++)
            {
                var along = sides[i % 3];
                var from = sides[(i + 1) % 3] * (i / 3 % 2 * 2 - 1) + sides[(i + 2) % 3] * (i / 6 * 2 - 1);
                var share = Mathf.Clamp(Vector2.Dot(point - from, along) / Mathf.Max(along.sqrMagnitude, 1e-12f), -1, 1);
                var near = from + along * share;
                var apart = (point - near).sqrMagnitude;
                if (apart < least)
                {
                    (best, least) = (near, apart);
                }
            }
            return best;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }
    }
}
