using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    // Pieces seen as one surface.
    internal struct ClayGroup
    {
        internal FixedList4096Bytes<ClayPiece> Pieces;
        internal float Blend;
        // Clay that does not hold on to the hull must not borrow any from it.
        internal bool Hull;

        // Never more than the distance from any point of a box. Exact for a single point, which has no sides. A piece
        // that stays more than a blend beyond what melted before cannot change it, so only its bounds are measured: no
        // piece comes nearer the box than its middle less its own reach and the box's.
        internal readonly float Nearest(float3 center, float3x3 sides)
        {
            var distance = Hull ? ShipSolid.Hull.Nearest(center, sides) : float.MaxValue;
            var reach = math.length(sides.c0) + math.length(sides.c1) + math.length(sides.c2) + ClayField.Rounding;
            for (var i = 0; i < Pieces.Length; i++)
            {
                if (math.distance(center, Pieces[i].Center) - Pieces[i].Bound() - reach < distance + Blend)
                {
                    distance = ClayField.Melt(distance, Pieces[i].Nearest(center, sides), Blend);
                }
            }
            return distance;
        }
    }
}
