using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // How close to and how far from the followed ship the flight camera may be. Bigger ships and stations widen these.
    internal static class FlightView
    {
        // Distance along the line of sight, in world units, where the whole parking orbit and the stations beside it
        // are still in view.
        internal const float Far = 130;
        // Share of the narrower half of the view that the ship may fill at the near limit.
        private const float Fill = 0.95f;
        // Always this much room between the ship and the camera, well clear of the near clip plane.
        private const float Gap = 1;
        // The usual view suits ships whose near limit is up to this many times closer. Larger ones start further out.
        private const float StartPerNear = 5;

        // Closest the camera may come to a ship that reaches this far from its centre.
        internal static float Near(float radius, float verticalFov, float aspect)
        {
            var half = math.radians(verticalFov) / 2;
            var narrower = math.min(half, math.atan(math.tan(half) * aspect));
            return math.max(radius / (Fill * math.sin(narrower)), radius + Gap);
        }

        internal static float Start(float near, float usual)
        {
            return math.max(usual, StartPerNear * near);
        }

        internal static float Farthest(float near, float usual)
        {
            return math.max(Far, Start(near, usual));
        }
    }
}
