using System;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    internal static class ShipClay
    {
        internal const string Hull = "hull.command";
        internal const string Wings = "solar.wings";
        internal const string Booster = "drive.booster";
        // In orbit every design is drawn at about a quarter of its size in the yard, by the frame of ClayShipAuthoring.
        internal const float FlightScale = 0.245f;
        // Where each stack of pleats hinges, and the inner half size and corner radius of the arm that carries it.
        internal const float HingeDistance = 3;
        internal static readonly float4 Spar = new(0.08f, 0.05f, 1, 0.1f);
        // The folded stack, in the same way, and where it sits on one side.
        private static readonly float4 Pleats = new(0.7f, 0.35f, 0.3f, 0.1f);
        private static readonly float3 PleatsCenter = new(0, 0.41f, 3.38f);

        // Expects a blueprint that passed TryDerive, so every part has a known ID and a usable pose.
        internal static ClayField Build(ShipBlueprint blueprint)
        {
            var field = new ClayField();
            foreach (var part in blueprint.Parts)
            {
                if (Shape(part.Id) is { } shape)
                {
                    field.Pieces.Add(Piece(part, shape));
                    if (part.Join == ClayJoin.Soft)
                    {
                        // Without soft pieces nothing melts, and the surface needs no room for it.
                        field.Blend = blueprint.Blend;
                    }
                }
            }
            return field;
        }

        // How far the clay reaches from the ship's centre in orbit. Wings fold and unfold, so like flames they do not count.
        internal static float FlightReach(in ClayField field)
        {
            return field.Reach() * FlightScale;
        }

        // The clay of one part without the hull, as the tray pictures it. Null for parts that are not clay.
        internal static ClayField? Alone(ShipPart part)
        {
            return Shape(part.Id) is { } shape ? ClayField.Lone(Piece(part, shape)) : null;
        }

        // Depth along the ray to a movable part, or the limit if the ray misses it.
        internal static float Hit(Ray ray, ShipPart part, float limit)
        {
            if (Shape(part.Id) is { } shape)
            {
                return March(ray, Piece(part, shape).Distance, limit);
            }
            if (part.Id != Wings)
            {
                return limit;
            }
            var mount = Mount(part);
            return March(ray, point => WingDistance(mount.Local(point)), limit);
        }

        // From where to where a part reaches along a direction, measured from the ship's origin. Of the hull only its block.
        internal static float2 Span(ShipPart part, float3 direction)
        {
            if (part.Id == Hull)
            {
                var (center, block) = (math.dot(ClayField.HullCenter, direction), ClayField.HullBlock);
                var reach = math.dot(math.abs(direction), block.xyz) + block.w;
                return new float2(center - reach, center + reach);
            }
            var mount = Mount(part);
            var middle = math.dot(mount.Center, direction);
            if (Shape(part.Id) is { } shape)
            {
                var piece = Piece(part, shape);
                return new float2(middle - piece.Extent(-direction), middle + piece.Extent(direction));
            }
            var local = math.rotate(math.conjugate(mount.Rotation), direction);
            var spar = 2 * math.abs(local.z) + math.dot(math.abs(local), Spar.xyz) + Spar.w;
            var pleats = PleatsCenter.z * math.abs(local.z) + math.dot(math.abs(local), Pleats.xyz) + Pleats.w;
            var raised = PleatsCenter.y * local.y;
            return new float2(middle + math.min(-spar, raised - pleats), middle + math.max(spar, raised + pleats));
        }

        // Saves may be slightly off unit length. That would stretch distances and tear the mesh.
        internal static ClayPiece Mount(ShipPart part)
        {
            return new ClayPiece { Center = part.Position, Rotation = math.normalize(part.Rotation) };
        }

        // The wings prefab is modelled around the hull. This is where the module attaches.
        internal static Vector3 WingRoot(GameObject wings)
        {
            var hinge = wings.transform.GetChild(0).localPosition;
            return new Vector3(hinge.x, hinge.y, 0);
        }

        // Hangs a copy of the wings prefab from the point where the module attaches. Place the mount like the part.
        internal static Transform HangWings(GameObject prefab, Transform parent)
        {
            var mount = new GameObject("Wing mount").transform;
            mount.SetParent(parent, false);
            UnityEngine.Object.Instantiate(prefab, mount).transform.localPosition = -WingRoot(prefab);
            return mount;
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

        // A spar and a folded stack of pleats on each side, matching the Solar wings prefab.
        private static float WingDistance(float3 p)
        {
            p.z = math.abs(p.z);
            var spar = ClayPiece.RoundedBlock(p - new float3(0, 0, 2), Spar.xyz, Spar.w);
            var pleats = ClayPiece.RoundedBlock(p - PleatsCenter, Pleats.xyz, Pleats.w);
            return math.min(spar, pleats);
        }

        private static ClayPiece Piece(ShipPart part, ClayShape shape)
        {
            var piece = Mount(part);
            piece.Shape = shape;
            piece.Hard = part.Join == ClayJoin.Hard;
            return piece;
        }

        private static ClayShape? Shape(string id)
        {
            return id switch
            {
                // The field always contains the hull. Solar wings unfold, so they stay separate from the clay.
                Hull or Wings => null,
                Booster => ClayShape.Booster,
                "tank.standard" => ClayShape.Tank,
                "collector.scoop" => ClayShape.Collector,
                "hold.standard" => ClayShape.Hold,
                "hold.large" => ClayShape.LargeHold,
                "frame.beam" => ClayShape.Beam,
                _ => throw new ArgumentOutOfRangeException(nameof(id), id, "No clay shape for this module.")
            };
        }
    }
}
