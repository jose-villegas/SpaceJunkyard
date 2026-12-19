using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    internal enum ClayShape
    {
        Booster,
        Tank
    }

    internal struct ClayPiece
    {
        internal float3 Center;
        internal ClayShape Shape;

        internal float Distance(float3 point)
        {
            var p = point - Center;
            if (Shape == ClayShape.Tank)
            {
                p.x -= math.clamp(p.x, -0.22f, 0.22f);
                return math.length(p) - 0.55f;
            }

            // Rounded cylinder along the thrust axis, with a raised exhaust collar.
            var radial = math.length(p.yz);
            var q = new float2(math.abs(p.x) - 0.95f, radial - 0.22f);
            var core = math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - 0.39f;
            var collar = math.length(new float2(p.x - 0.89f, radial - 0.54f)) - 0.115f;
            return math.min(core, collar);
        }
    }

    // A value snapshot lets the next edit proceed while Burst meshes the previous one.
    internal struct ClayField
    {
        internal FixedList128Bytes<ClayPiece> Pieces;
        internal float Blend;

        internal float Distance(float3 point)
        {
            var distance = Hull(point);
            for (var i = 0; i < Pieces.Length; i++)
            {
                var next = Pieces[i].Distance(point);
                var overlap = math.max(0, Blend - math.abs(next - distance));
                distance = math.min(distance, next) - overlap * overlap / math.max(4 * Blend, 0.00001f);
            }
            return distance;
        }

        internal float3 Normal(float3 point)
        {
            var step = new float3(0.018f, 0, 0);
            var gradient = new float3(
                Distance(point + step) - Distance(point - step),
                Distance(point + step.yxz) - Distance(point - step.yxz),
                Distance(point + step.yzx) - Distance(point - step.yzx));
            return math.normalizesafe(gradient, new float3(0, 1, 0));
        }

        // UV0 carries the closest brush's local position. Signed coverage selects its paint.
        internal float4 PaintCoordinates(float3 point)
        {
            var nearest = float.MaxValue;
            var closest = default(ClayPiece);
            for (var i = 0; i < Pieces.Length; i++)
            {
                var piece = Pieces[i];
                var distance = piece.Distance(point);
                if (distance < nearest)
                {
                    nearest = distance;
                    closest = piece;
                }
            }
            var weight = math.saturate(0.5f + 3 * (Hull(point) - nearest));
            return new float4(point - closest.Center, closest.Shape == ClayShape.Tank ? -weight : weight);
        }

        private static float Hull(float3 p)
        {
            var q = math.abs(p + new float3(0.12f, 0.14f, 0)) - new float3(1.34f, 0.095f, 0.46f);
            return math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - 0.81f;
        }
    }
}
