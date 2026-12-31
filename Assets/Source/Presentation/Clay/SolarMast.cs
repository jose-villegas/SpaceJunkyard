using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    // What stands on the clay foot of a wing: the mast, the bar across its end that holds the pleats, and the hinge that the
    // panels open from. As large as a piece of clay, so a list holds as many of them.
    internal struct SolarMast
    {
        // Holds the mast and the bar as modelled, both with round ends.
        internal const float Radius = 0.18f;
        // Up to here the mast may stand in clay, its own foot included.
        private const float Rooted = 0.5f;
        // From the middle of the bar to where either end begins to round off.
        private const float Bar = 0.14f;
        // Seen from the hinge. The bar lies along x and does not roll with the panels.
        private static readonly float3 BarMiddle = new(0, 0.015f, -0.14f);

        // With z out along the mast, and y where the folded pleats stand up.
        internal RigidTransform Hinge;
        // From the middle of the foot to the hinge.
        internal float Length;

        // From a point anywhere on the ship.
        internal readonly float Distance(float3 point)
        {
            var place = math.transform(math.inverse(Hinge), point);
            var mast = math.distance(place, new float3(0, 0, math.clamp(place.z, -Length, 0)));
            var bar = math.distance(place, BarMiddle + new float3(math.clamp(place.x, -Bar, Bar), 0, 0));
            return math.min(mast, bar) - Radius;
        }

        // The next place that has to be free, along the mast and then along the bar, starting with none.
        internal readonly bool Next(ref float along, float free)
        {
            var next = along < Rooted ? Rooted : along + math.max(free, Radius / 4);
            // What is free around the mast says nothing about the ends of the bar.
            along = along < Length ? math.min(next, Length) : next;
            return along <= Length + 2 * Bar;
        }

        internal readonly float3 At(float along)
        {
            var past = along - Length;
            return math.transform(Hinge, past < 0 ? new float3(0, 0, past) : BarMiddle + new float3(past - Bar, 0, 0));
        }
    }
}
