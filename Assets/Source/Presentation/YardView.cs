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

        // The point to look at and turn around, no farther from the middle than the area reaches as seen from here. It
        // lies on the bench where the view meets that well. Sliding it along the line of sight does not show.
        internal static Vector3 Keep(Vector3 point, Quaternion view, Vector3 middle, Vector3 reach)
        {
            var seen = Quaternion.Inverse(view) * (point - middle);
            seen.x = Limit(seen.x, view * Vector3.right, reach);
            seen.y = Limit(seen.y, view * Vector3.up, reach);
            var forward = view * Vector3.forward;
            if (!IsShallow(forward))
            {
                seen.z = -(view * new Vector3(seen.x, seen.y, 0)).y / forward.y;
            }
            seen.z = Limit(seen.z, forward, reach);
            return middle + view * seen;
        }

        private static float Limit(float value, Vector3 along, Vector3 reach)
        {
            var most = Mathf.Abs(along.x) * reach.x + Mathf.Abs(along.y) * reach.y + Mathf.Abs(along.z) * reach.z;
            return Mathf.Clamp(value, -most, most);
        }

        private static bool IsShallow(Vector3 forward)
        {
            return Mathf.Abs(forward.y) < Mathf.Sin(Shallow * Mathf.Deg2Rad) - 1e-4f;
        }
    }
}
