using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Stands a wing on the clay, with its mast straight out from the surface.
    internal struct Footing
    {
        private const float Step = 0.01f;
        // On a floor or below a ceiling neither way round has the folded pleats on top. Then the wing stays as it was.
        private const float Level = 0.1f;

        // Without the wing itself and whatever hangs on it.
        internal ClayField Clay;

        // Depth along the ray to the clay, the deck or the fin, or the limit if it misses them all.
        internal readonly float Depth(Ray ray, float limit)
        {
            return ShipClay.March(ray, Distance, limit);
        }

        // The place on the surface nearest to this one, and the turn that a wing with this turn takes there.
        internal readonly Pose At(float3 place, Quaternion turn, in SolarMast mast)
        {
            var normal = math.up();
            for (var i = 0; i < 4; i++)
            {
                normal = Normal(place, normal);
                place -= normal * Distance(place);
            }
            var was = new float3x3(math.mul(turn, mast.Hinge.rot));
            // The front looks along the ship, or across it at the nose and the tail.
            var along = math.abs(normal.x) < 0.9f ? new float3(1, 0, 0) : new float3(0, 0, 1);
            var front = math.normalize(along - math.dot(along, normal) * normal);
            var pleats = math.cross(normal, front).y;
            front *= (math.abs(pleats) > Level ? pleats : math.dot(front, was.c0)) < 0 ? -1 : 1;
            var hinge = new quaternion(new float3x3(front, math.cross(normal, front), normal));
            return new Pose(place, math.normalize(math.mul(hinge, math.conjugate(mast.Hinge.rot))));
        }

        private readonly float Distance(float3 point)
        {
            return math.min(Clay.Distance(point), math.min(ShipSolid.Deck.Distance(point), ShipSolid.Fin.Distance(point)));
        }

        private readonly float3 Normal(float3 point, float3 otherwise)
        {
            var slope = new float3();
            for (var i = 0; i < 3; i++)
            {
                var step = new float3();
                step[i] = Step;
                slope[i] = Distance(point + step) - Distance(point - step);
            }
            return math.normalizesafe(slope, otherwise);
        }
    }
}
