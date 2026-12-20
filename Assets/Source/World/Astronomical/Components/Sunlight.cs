using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Astronomical
{
    public struct Sunlight : IComponentData
    {
        public float Range;
    }

    public struct ShadowCaster : IComponentData
    {
        public float Radius;

        internal readonly bool Blocks(float3 offset, float3 toSun, float distanceSquared)
        {
            // Clamp to the segment: bodies beyond either endpoint cannot cast back along the ray.
            var nearest = math.saturate(math.dot(offset, toSun) / distanceSquared);
            return math.lengthsq(offset - nearest * toSun) < Radius * Radius;
        }
    }
}
