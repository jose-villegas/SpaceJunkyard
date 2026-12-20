using System;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    internal static class ShipClay
    {
        internal const string Wings = "solar.wings";

        // Expects a blueprint that passed TryDerive, so every part has a known ID and a usable pose.
        internal static ClayField Build(ShipBlueprint blueprint)
        {
            var field = new ClayField { Blend = blueprint.Blend };
            foreach (var part in blueprint.Parts)
            {
                if (Shape(part.Id) is { } shape)
                {
                    field.Pieces.Add(Piece(part, shape));
                }
            }
            return field;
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
            var mount = new ClayPiece { Center = part.Position, Rotation = math.normalize(part.Rotation) };
            return March(ray, point => WingDistance(mount.Local(point)), limit);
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
            var spar = ClayPiece.RoundedBlock(p - new float3(0, 0, 2), new float3(0.08f, 0.05f, 1), 0.1f);
            var pleats = ClayPiece.RoundedBlock(p - new float3(0, 0.41f, 3.38f), new float3(0.7f, 0.35f, 0.3f), 0.1f);
            return math.min(spar, pleats);
        }

        private static ClayPiece Piece(ShipPart part, ClayShape shape)
        {
            return new ClayPiece
            {
                Center = part.Position,
                Shape = shape,
                // Saves may be slightly off unit length. That would stretch distances and tear the mesh.
                Rotation = math.normalize(part.Rotation)
            };
        }

        private static ClayShape? Shape(string id)
        {
            return id switch
            {
                // The field always contains the hull. Solar wings unfold, so they stay separate from the clay.
                "hull.command" or Wings => null,
                "drive.booster" => ClayShape.Booster,
                "tank.standard" => ClayShape.Tank,
                "collector.scoop" => ClayShape.Collector,
                "hold.standard" => ClayShape.Hold,
                "hold.large" => ClayShape.LargeHold,
                _ => throw new ArgumentOutOfRangeException(nameof(id), id, "No clay shape for this module.")
            };
        }
    }
}
