using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Pieces seen as one surface.
    internal struct ClayGroup
    {
        internal FixedList512Bytes<ClayPiece> Pieces;
        internal float Blend;
        // Clay that does not hold on to the hull must not borrow any from it.
        internal bool Hull;

        // Never more than the distance from any point of a box. Exact for a single point, which has no sides.
        internal readonly float Nearest(float3 center, float3x3 sides)
        {
            var distance = Hull ? ShipSolid.Hull.Nearest(center, sides) : float.MaxValue;
            for (var i = 0; i < Pieces.Length; i++)
            {
                distance = ClayField.Melt(distance, Pieces[i].Nearest(center, sides), Blend);
            }
            return distance;
        }
    }
}
