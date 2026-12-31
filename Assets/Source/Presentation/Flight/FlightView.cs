using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Flight
{
    // How close to and how far from the followed ship the flight camera may be. Bigger ships, longer trips and stations
    // further out widen these.
    internal static class FlightView
    {
        // Share of the narrower half of the view that the ship may fill at the near limit.
        private const float Fill = 0.95f;
        // Always this much room between the ship and the camera, well clear of the near clip plane.
        private const float Gap = 1;
        // The usual view suits ships whose near limit is up to this many times closer. Larger ones start further out.
        private const float StartPerNear = 5;
        // Share of each half of the view that the farthest view may use, leaving a margin at every edge.
        private const float Edge = 0.96f;
        // Stations and pockets stand out this far from the line of their orbit.
        private const float Clearance = 2;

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

        // How far from the ship the farthest view must reach, wherever the ship is on its orbit: across the whole of that
        // orbit, the one it is heading for, and the ring of stations and pockets around the same planet.
        internal static float Reach(OrbitShape path, double arrival, double ring)
        {
            var ship = path.High;
            return (float)(ship + math.max(ship, math.max(arrival, ring + Clearance)));
        }

        // Far enough to see everything within reach of the ship in its orbital plane, looking down at this tilt.
        internal static float Far(float reach, float verticalFov, float aspect, float tilt)
        {
            var up = Edge * math.tan(math.radians(verticalFov) / 2);
            var side = up * aspect;
            math.sincos(math.radians(tilt), out var sin, out var cos);
            // The nearest point below the ship sets the bottom edge, and the sides take the widest point at any depth.
            return reach * math.max(sin / up + cos, math.sqrt(1 / (side * side) + cos * cos));
        }

        internal static float Farthest(float near, float usual, float far)
        {
            return math.max(far, Start(near, usual));
        }
    }
}
