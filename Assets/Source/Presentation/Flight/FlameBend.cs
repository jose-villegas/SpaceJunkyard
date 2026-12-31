using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Flight
{
    // The middle line of a flame whose engine leans its push. It runs along the opening, bends just behind the rim and is
    // straight from there on, so it clears the clay of any opening. EngineFlame.shader draws the same line.
    internal static class FlameBend
    {
        // The bend takes 0.3 of the opening's width, here as a share of its radius.
        internal const float Share = 0.6f;
        // The shader can widen the veil to just under twice the nozzle radius.
        private const float BoundsDiameter = 4;
        // Instead of a bend of no length, which could not be divided by.
        private const float Least = 1e-5f;

        // The bend never starts before the root of the flame.
        internal static float Length(float rim, float radius)
        {
            return math.clamp(rim, Least, radius * Share);
        }

        // Where the flame goes for a push in the clay's frame: against it, or along the opening without one.
        internal static float3 Way(float3 push, float3 axis, float4x4 frame)
        {
            return math.normalizesafe(math.rotate(frame, -push), axis);
        }

        // How far from the root the point is that lies so far along the flame. Axis and way have a length of 1.
        internal static float3 At(float3 axis, float3 way, float rim, float bend, float along)
        {
            var slope = way / math.dot(way, axis) - axis;
            var inside = math.min(along, rim);
            var turned = math.max(0, inside - rim + bend);
            return axis * inside + slope * (turned * turned / (2 * bend)) + way * (along - inside);
        }

        // Around the part of the flame between two distances from its root.
        internal static Bounds Bounds(float3 root, float3 axis, float3 way, float2 rimAndBend, float2 span, float radius)
        {
            var (rim, bend) = (rimAndBend.x, rimAndBend.y);
            var bounds = new Bounds(root + At(axis, way, rim, bend, span.x), Vector3.zero);
            bounds.Encapsulate(root + At(axis, way, rim, bend, math.clamp(rim, span.x, span.y)));
            bounds.Encapsulate(root + At(axis, way, rim, bend, span.y));
            bounds.size += (Vector3)(float3)(radius * BoundsDiameter);
            return bounds;
        }
    }
}
