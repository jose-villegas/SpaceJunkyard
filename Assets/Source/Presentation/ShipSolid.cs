using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // A clay module or one of the fixed shapes around it, with the distance to its surface.
    internal struct ShipSolid
    {
        internal ClayPiece Piece;
        // Inner half size and corner radius. Zero for a clay module, which has its own shape.
        internal float4 Block;
        // Turns the block into an upright disc of this radius, stretched along x.
        internal float Disc;

        internal static ShipSolid Hull => new(ClayField.HullCenter, ClayField.HullBlock);
        // The flight deck and tail fin as modelled. Parts may hang on these, so they stay within 0.1 of the meshes.
        internal static ShipSolid Deck =>
            new(new float3(-0.867f, 1.019f, 0), new float4(0.243f, 0, 0, 0.638f)) { Disc = 0.614f };
        internal static ShipSolid Fin
        {
            get
            {
                var fin = new ShipSolid(new float3(1.441f, 0.98f, 0), new float4(0.259f, 0.608f, 0, 0.186f));
                fin.Piece.Rotation = quaternion.RotateZ(-0.457f);
                return fin;
            }
        }

        // Roomy boxes around the same details, for anything that must not touch them.
        internal static ShipSolid DeckBounds => new(new float3(-0.92f, 1, 0), new float4(0.9f, 0.2f, 0.73f, 0.6f));
        internal static ShipSolid FinBounds => new(new float3(1.42f, 0.98f, 0), new float4(0.54f, 0.66f, 0.04f, 0.2f));
        internal static ShipSolid AntennaBounds =>
            new(new float3(0.07f, 2.1f, 0.17f), new float4(0.1f, 0.33f, 0.01f, 0.2f));

        internal ShipSolid(float3 center, float4 block)
        {
            this = default;
            Piece = new ClayPiece { Center = center, Rotation = quaternion.identity };
            Block = block;
        }

        // The arm on one side of a set of solar wings.
        internal static ShipSolid Spar(in ClayPiece wing, int side)
        {
            var spar = new ShipSolid(wing.Center + math.rotate(wing.Rotation, new float3(0, 0, 2 * side)), ShipClay.Spar);
            spar.Piece.Rotation = wing.Rotation;
            // Arms are not clay, so nothing flows into them.
            spar.Piece.Hard = true;
            return spar;
        }

        internal readonly float Distance(float3 point)
        {
            if (Block.w == 0)
            {
                return Piece.Distance(point);
            }
            var p = Piece.Local(point);
            if (Disc > 0)
            {
                var radius = math.length(new float2(math.max(math.abs(p.x) - Block.x, 0), p.z));
                return ClayPiece.RoundedBlock(new float3(radius, p.y, 0), new float3(Disc, Block.y, 0), Block.w);
            }
            return ClayPiece.RoundedBlock(p, Block.xyz, Block.w);
        }

        // Bouncing between the two surfaces closes in on the shortest gap. Along a beam it can settle on the wrong band,
        // so a beam also starts from each band.
        internal readonly float Gap(in ShipSolid other)
        {
            var gap = Gap(other, Piece.Center);
            if (Block.w == 0 && Piece.Shape == ClayShape.Beam)
            {
                // The middle band is where the search began.
                for (var band = -2; band <= 2 && gap > 0.001f; band += band == -1 ? 2 : 1)
                {
                    var start = Piece.Center + math.rotate(Piece.Rotation, new float3(ClayPiece.BandStep * band, 0, 0));
                    gap = math.min(gap, Gap(other, start));
                }
            }
            return gap;
        }

        // Once a bounce comes back to the very point it began from, every later one would too, so it stops there.
        private readonly float Gap(in ShipSolid other, float3 point)
        {
            var gap = float.MaxValue;
            for (var i = 0; i < 40 && gap > 0.001f; i++)
            {
                var start = point;
                point = other.Pull(point);
                gap = math.min(gap, math.max(0, Distance(point)));
                point = Pull(point);
                if (math.all(math.asuint(point) == math.asuint(start)))
                {
                    break;
                }
            }
            return gap;
        }

        // True if some of the clay is within reach. Melted clay swells past its pieces and can be hollow, so bouncing could
        // miss it. Counts the boxes it looked at.
        internal readonly bool Meets(in ClayGroup clay, float reach, ref int boxes)
        {
            // Boxes lie along the part's own axes, so faces that almost touch are told apart at once.
            var axes = new float3x3(Piece.Rotation);
            var open = new FixedList4096Bytes<float3x2>();
            if (clay.Hull || clay.Pieces.Length > 0)
            {
                open.Add(new float3x2(Piece.Center, (Block.w == 0 ? Piece.Size() : Block.xyz + Block.w) + reach));
            }
            while (open.Length > 0)
            {
                var (center, half) = (open[^1].c0, open[^1].c1);
                open.Length--;
                boxes++;
                var gap = math.max(Distance(center) - reach, clay.Nearest(center, default));
                if (gap <= 0)
                {
                    return true;
                }
                var sides = new float3x3(axes.c0 * half.x, axes.c1 * half.y, axes.c2 * half.z);
                var radius = math.length(half);
                // Surfaces that touch overlap by half the reach, so a box that small cannot hide a contact.
                if (gap > radius || radius < reach / 2 ||
                    math.max(Nearest(center, sides) - reach, clay.Nearest(center, sides)) > 0)
                {
                    continue;
                }
                var longest = half.x >= math.cmax(half.yz) ? 0 : half.y >= half.z ? 1 : 2;
                half[longest] /= 2;
                var step = sides[longest] / 2;
                open.Add(new float3x2(center - step, half));
                open.Add(new float3x2(center + step, half));
            }
            return false;
        }

        // Never more than the distance from any point of a box. Expects a clay module or a plain block, not a disc.
        internal readonly float Nearest(float3 center, float3x3 sides)
        {
            return Block.w == 0
                ? Piece.Nearest(center, sides)
                : ClayPiece.RoundedBlock(Piece.Corner(center, sides), Block.xyz, Block.w);
        }

        // Closest point on the surface, or the point itself if it is already inside.
        private readonly float3 Pull(float3 point)
        {
            var distance = Distance(point);
            if (distance <= 0)
            {
                return point;
            }
            var slope = float3.zero;
            for (var axis = 0; axis < 3; axis++)
            {
                var step = float3.zero;
                step[axis] = 0.002f;
                slope[axis] = Distance(point + step) - Distance(point - step);
            }
            return point - distance * math.normalizesafe(slope);
        }
    }
}
