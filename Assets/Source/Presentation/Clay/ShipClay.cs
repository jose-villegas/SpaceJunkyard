using System;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Clay
{
    internal static class ShipClay
    {
        internal const string Hull = "hull.command";
        internal const string Wing = "solar.wing";
        internal const string Booster = "drive.booster";
        internal const string Tank = "tank.standard";
        // In orbit every design is drawn at about a quarter of its size in the yard, by the frame of ClayShipAuthoring.
        internal const float FlightScale = 0.245f;
        // The folded stack of pleats seen from its hinge: the inner half size and corner radius of a block, and its middle.
        private static readonly float4 Pleats = new(0.7f, 0.35f, 0.3f, 0.1f);
        private static readonly float3 PleatsCenter = new(0, 0.41f, 0.38f);

        internal static float FoldedReach(float mast)
        {
            return math.length(PleatsCenter + Pleats.xyz + new float3(0, 0, mast)) + Pleats.w;
        }

        // Expects a blueprint that passed TryDerive, so every part has a known ID and a usable pose.
        internal static ClayField Build(ShipBlueprint blueprint)
        {
            var field = new ClayField();
            foreach (var part in blueprint.Parts)
            {
                if (IsClay(part.Id, out var clay))
                {
                    field.Pieces.Add(Piece(part, clay));
                    if (part.Join == ClayJoin.Soft)
                    {
                        // Without soft pieces nothing melts, and the surface needs no room for it.
                        field.Blend = blueprint.Blend;
                    }
                }
            }
            return field;
        }

        // Whether a part has a piece in the field. Pieces come in the order of their parts.
        internal static bool IsPiece(ShipPart part)
        {
            return IsClay(part.Id, out _);
        }

        // How far the clay reaches from the ship's centre in orbit, the feet of wings included. Like flames, the masts and panels on
        // them do not count.
        internal static float FlightReach(in ClayField field)
        {
            return field.Reach() * FlightScale;
        }

        // The clay of one part without the hull, as the tray pictures it.
        internal static ClayField? Alone(ShipPart part)
        {
            return IsClay(part.Id, out var clay) ? ClayField.Lone(Piece(part, clay)) : null;
        }

        // Depth along the ray to a movable part, or the limit if the ray misses it.
        internal static float Hit(Ray ray, ShipPart part, float limit)
        {
            if (!IsClay(part.Id, out var clay))
            {
                return limit;
            }
            var depth = March(ray, Piece(part, clay).Distance, limit);
            return TryMount(part, out var mast) ? March(ray, point => math.min(mast.Distance(point), PleatsDistance(mast, point)), depth) : depth;
        }

        // From where to where a part reaches along a direction, measured from the ship's origin. Its clay can swell by so much
        // where it melts. Masts and panels are none.
        internal static float2 Span(ShipPart part, float3 direction, float swell = 0)
        {
            if (part.Id == Hull)
            {
                return new float2(-PartTable.Extent(PartTable.Hull, -direction) - swell, PartTable.Extent(PartTable.Hull, direction) + swell);
            }
            IsClay(part.Id, out var clay);
            var piece = Piece(part, clay);
            var middle = math.dot(piece.Center, direction);
            var span = new float2(middle - piece.Extent(-direction) - swell, middle + piece.Extent(direction) + swell);
            if (!TryMount(part, out var mast))
            {
                return span;
            }
            var wing = WingSpan(mast, direction);
            return new float2(math.min(span.x, wing.x), math.max(span.y, wing.y));
        }

        // The same for the hinge and the folded panels on this mast. The rest of it lies between them and its foot.
        internal static float2 WingSpan(in SolarMast mast, float3 direction)
        {
            var tip = math.dot(mast.Hinge.pos, direction);
            var local = math.rotate(math.conjugate(mast.Hinge.rot), direction);
            var pleats = math.dot(math.abs(local), Pleats.xyz) + Pleats.w;
            var folded = tip + math.dot(local, PleatsCenter);
            return new float2(math.min(tip - SolarMast.Radius, folded - pleats), math.max(tip + SolarMast.Radius, folded + pleats));
        }

        // The mast of a wing where it stands on the ship. False for all other parts.
        internal static bool TryMount(ShipPart part, out SolarMast mast)
        {
            var wing = PartLibrary.TryFindMast(part.Id, out mast);
            mast.Hinge = wing ? math.mul(new RigidTransform(math.normalize(part.Rotation), part.Position), mast.Hinge) : default;
            return wing;
        }

        // Of all wings, in the order of their parts.
        internal static FixedList4096Bytes<SolarMast> Masts(ShipBlueprint blueprint)
        {
            var masts = new FixedList4096Bytes<SolarMast>();
            foreach (var part in blueprint.Parts)
            {
                if (TryMount(part, out var mast))
                {
                    masts.Add(mast);
                }
            }
            return masts;
        }

        // Hangs a copy of the wing prefab, which begins at its hinge, from the mast.
        internal static void Hang(Transform wing, in SolarMast mast)
        {
            wing.SetLocalPositionAndRotation(mast.Hinge.pos, mast.Hinge.rot);
        }

        internal static float March(Ray ray, Func<float3, float> distance, float limit)
        {
            var depth = 0f;
            for (var step = 0; step < 48 && depth < limit; step++)
            {
                var gap = distance(ray.GetPoint(depth));
                if (gap < 0.003f)
                {
                    return depth;
                }
                depth += gap;
            }
            return limit;
        }

        private static float PleatsDistance(in SolarMast mast, float3 point)
        {
            return ClayPiece.RoundedBlock(math.transform(math.inverse(mast.Hinge), point) - PleatsCenter, Pleats.xyz, Pleats.w);
        }

        // Saves may be slightly off unit length. That would stretch distances and tear the mesh.
        private static ClayPiece Piece(ShipPart part, ushort clay)
        {
            return new ClayPiece
            {
                Center = part.Position, Rotation = math.normalize(part.Rotation), Part = clay, Hard = part.Join == ClayJoin.Hard
            };
        }

        // The field always contains the hull.
        private static bool IsClay(string id, out ushort part)
        {
            if (!PartLibrary.TryFind(id, out part))
            {
                throw new ArgumentOutOfRangeException(nameof(id), id, "No clay for this module.");
            }
            return part != PartTable.Hull;
        }
    }
}
