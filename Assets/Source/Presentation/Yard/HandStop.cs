using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard
{
    // Tells the hand once that a part goes no farther, however long it pushes or trembles there.
    internal struct HandStop
    {
        // It has to be free and this many points away before the next stop is told.
        internal const float Again = 24;

        private float3 _where;
        private bool _told;

        // True if the hand, which is here now, should feel it.
        internal bool Tells(bool stops, float3 hand)
        {
            if (!stops)
            {
                _told &= math.distance(hand, _where) <= Again;
                return false;
            }
            var first = !_told;
            (_told, _where) = (true, hand);
            return first;
        }
    }
}
