using System;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    internal static class ShipClay
    {
        internal const float Blend = 0.48f;

        // Expects a blueprint that passed TryDerive, so every part has a known ID and a usable pose.
        internal static ClayField Build(ShipBlueprint blueprint)
        {
            var field = new ClayField { Blend = Blend };
            foreach (var part in blueprint.Parts)
            {
                if (Shape(part.Id) is { } shape)
                {
                    field.Pieces.Add(new ClayPiece
                    {
                        Center = part.Position,
                        Shape = shape,
                        // Saves may be slightly off unit length. That would stretch distances and tear the mesh.
                        Rotation = math.normalize(part.Rotation)
                    });
                }
            }
            return field;
        }

        private static ClayShape? Shape(string id)
        {
            return id switch
            {
                // The field always contains the hull. Solar wings unfold, so they stay separate from the clay.
                "hull.command" or "solar.wings" => null,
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
