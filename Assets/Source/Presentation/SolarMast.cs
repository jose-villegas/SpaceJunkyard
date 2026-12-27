using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // What stands on the clay foot of a wing: the mast, and at its end the hinge that the panels open from. As large as a
    // piece of clay, so a list holds as many of them.
    internal struct SolarMast
    {
        // Holds the mast as modelled.
        internal const float Radius = 0.18f;
        // Up to here the mast may stand in clay, its own foot included.
        private const float Rooted = 0.5f;

        // With z out along the mast, and y where the folded pleats stand up.
        internal RigidTransform Hinge;
        // From the middle of the foot to the hinge.
        internal float Length;

        // From a point anywhere on the ship.
        internal readonly float Distance(float3 point)
        {
            var place = math.transform(math.inverse(Hinge), point);
            return math.distance(place, new float3(0, 0, math.clamp(place.z, -Length, 0))) - Radius;
        }

        // The next place along the mast that has to be free, starting with none.
        internal readonly bool Next(ref float along, float free)
        {
            along = along < Rooted ? Rooted : along + math.max(free, Radius / 4);
            return along < Length;
        }

        internal readonly float3 At(float along)
        {
            return math.transform(Hinge, new float3(0, 0, along - Length));
        }
    }
}
