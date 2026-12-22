using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // A clay module or one of the fixed shapes around it, with the distance to its surface.
    internal struct ShipSolid
    {
        // Past the half width of a groove, and short of the next one.
        private const float Aside = 0.12f;
        // Where a collector's rim is, across and along it and above its middle.
        private const float RimAcross = 0.25f;
        private const float RimAlong = 0.4f;
        private const float RimHeight = 0.26f;
        // Where a booster's collar stands out most, along it and out from its axis.
        private const float CollarAlong = 0.89f;
        private const float CollarOut = 0.6f;
        // A gap this small ends the search for the shortest one.
        private const float Found = 0.001f;
        // Near enough to the surface to stop stepping towards it.
        private const float Landed = 0.0005f;
        // Half the longest side of the smallest box when settling a gap that the search left open.
        private const float Fine = 0.002f;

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

        // The shortest gap that bouncing between the two surfaces finds. Never less than the real gap.
        internal readonly float Gap(in ShipSolid other)
        {
            return Search(other, Found);
        }

        // True if the two solids come within reach. Boxes that stay farther apart never do; a search that finds the
        // surfaces within reach proves it; otherwise the gap is settled box by box. Counts the pairs settled that way and
        // their boxes.
        internal readonly bool Reaches(in ShipSolid other, float reach, ref int settled, ref int boxes)
        {
            if (Apart(other) > reach)
            {
                return false;
            }
            if (Search(other, reach) <= reach || other.Search(this, reach) <= reach)
            {
                return true;
            }
            settled++;
            // Over a cut the distance falls short, so it is better measured to a solid without one. Between two solids
            // with cuts, either way round may prove that they stay apart.
            return other.Exact() ? Settle(other, reach, ref boxes)
                : other.Settle(this, reach, ref boxes) && (Exact() || Settle(other, reach, ref boxes));
        }

        // Never more than the real gap: no point of either box comes that close to the other solid.
        internal readonly float Apart(in ShipSolid other)
        {
            return math.max(other.Nearest(Piece.Center, Sides()), Nearest(other.Piece.Center, other.Sides()));
        }

        // Starts from the middle, then from each band of a beam, round the collar of a booster, along the rim of a
        // collector or beside the grooves of a hold, where a bounce from the middle can settle in the wrong place.
        // Stops once a gap this small is found.
        internal readonly float Search(in ShipSolid other, float enough)
        {
            var gap = Bounce(other, Piece.Center, enough);
            for (var i = 0; i < Starts() && gap > enough; i++)
            {
                gap = math.min(gap, Bounce(other, Piece.Center + math.rotate(Piece.Rotation, Start(i)), enough));
            }
            return gap;
        }

        private readonly int Starts()
        {
            return Block.w != 0 ? 0 : Piece.Shape switch
            {
                ClayShape.Beam => 4,
                ClayShape.Booster => 6,
                ClayShape.Collector => 12,
                ClayShape.Hold or ClayShape.LargeHold => 6,
                _ => 0
            };
        }

        // Along the piece's own axes.
        private readonly float3 Start(int index)
        {
            var side = index % 2 == 0 ? 1 : -1;
            return Piece.Shape switch
            {
                // The middle band is where the search began.
                ClayShape.Beam => new float3(ClayPiece.BandStep * (index < 2 ? -1 - index : index - 1), 0, 0),
                ClayShape.Collector => Rim(index),
                ClayShape.Booster => Collar(index),
                _ => new float3x3(1, 0, 0, 0, 1, 0, 0, 0, 1)[index / 2] * side * Aside
            };
        }

        // Round a booster's collar, which stands out past the rest of it, every sixth of a turn.
        private static float3 Collar(int index)
        {
            var (sin, cos) = (math.sin(index * math.PI / 3), math.cos(index * math.PI / 3));
            return new float3(CollarAlong, CollarOut * cos, CollarOut * sin);
        }

        // Along both long sides of a collector's rim, middles first, then halfway out and at the corners, then the
        // middles of the short sides. Rims turned across each other cross away from their middles.
        private static float3 Rim(int index)
        {
            if (index >= 10)
            {
                return new float3(0, RimHeight, index % 2 == 0 ? RimAlong : -RimAlong);
            }
            var along = index / 2;
            var offset = (along + 1) / 2 * (along % 2 == 1 ? 1 : -1);
            return new float3(index % 2 == 0 ? RimAcross : -RimAcross, RimHeight, offset * RimAlong / 2);
        }

        // Only points that really reached a surface count. Exact shapes keep their own way: the gap is the distance from
        // where the other surface was reached. With a cut on either side, the gap is the distance between the two points
        // reached.
        private readonly float Bounce(in ShipSolid other, float3 point, float enough)
        {
            var gap = float.MaxValue;
            var exact = Exact() && other.Exact();
            for (var i = 0; i < 40 && gap > enough; i++)
            {
                var there = other.Pull(point, out var landed);
                if (!landed)
                {
                    break;
                }
                if (exact)
                {
                    gap = math.min(gap, math.max(0, Distance(there)));
                    point = Pull(there, out landed);
                    if (!landed)
                    {
                        break;
                    }
                    continue;
                }
                if (Distance(there) <= 0)
                {
                    return 0;
                }
                point = Pull(there, out landed);
                if (!landed)
                {
                    break;
                }
                gap = math.min(gap, math.distance(there, point));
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
                var step = Halve(ref half, sides);
                open.Add(new float3x2(center - step, half));
                open.Add(new float3x2(center + step, half));
            }
            return false;
        }

        // Splits a box across its longest side. Returns how far the middles of the halves lie from its own.
        private static float3 Halve(ref float3 half, float3x3 sides)
        {
            var longest = half.x >= math.cmax(half.yz) ? 0 : half.y >= half.z ? 1 : 2;
            half[longest] /= 2;
            return sides[longest] / 2;
        }

        // Never more than the distance from any point of a box. The block around a disc has empty corners, but no point of
        // the box comes closer than its middle less the radius, so small boxes tell them from the disc.
        internal readonly float Nearest(float3 center, float3x3 sides)
        {
            if (Block.w == 0)
            {
                return Piece.Nearest(center, sides);
            }
            var bound = Bound();
            var nearest = ClayPiece.RoundedBlock(Piece.Corner(center, sides), bound.xyz, bound.w);
            var radius = math.sqrt(math.lengthsq(sides.c0) + math.lengthsq(sides.c1) + math.lengthsq(sides.c2));
            return Disc > 0 ? math.max(nearest, Distance(center) - radius) : nearest;
        }

        // Inner half size and corner radius of a block around the solid, the block itself unless it is a disc.
        private readonly float4 Bound()
        {
            return Disc > 0 ? new float4(Block.x + Disc, Block.y, Disc, Block.w) : Block;
        }

        // Half the box around the solid, along its own axes, as columns.
        private readonly float3x3 Sides()
        {
            var half = Half();
            var axes = new float3x3(Piece.Rotation);
            return new float3x3(axes.c0 * half.x, axes.c1 * half.y, axes.c2 * half.z);
        }

        // Half the box around the solid along each of its own axes.
        private readonly float3 Half()
        {
            var bound = Bound();
            return Block.w == 0 ? Piece.Size() : bound.xyz + bound.w;
        }

        // Blocks, discs and parts without cuts reach their surface in one step.
        private readonly bool Exact()
        {
            return Block.w != 0 || Piece.Shape is ClayShape.Booster or ClayShape.Tank or ClayShape.Beam;
        }

        // A point on the surface, or the point itself if it is already inside. Exact shapes reach their surface in one
        // step, except where two parts of them are equally near and the step falls between them. Over a bowl or a groove
        // the distance falls short, and one step stops in the empty space there. Landed is false where the steps ran out
        // first.
        private readonly float3 Pull(float3 point, out bool landed)
        {
            var distance = Distance(point);
            for (var i = 0; i < 16 && distance > Landed; i++)
            {
                var slope = float3.zero;
                for (var axis = 0; axis < 3; axis++)
                {
                    var step = float3.zero;
                    step[axis] = 0.002f;
                    slope[axis] = Distance(point + step) - Distance(point - step);
                }
                point -= distance * math.normalizesafe(slope);
                distance = Distance(point);
            }
            landed = distance <= Landed;
            return point;
        }

        // Splits this solid's box until no part of it that may hold some of this solid comes within reach of the other,
        // which proves that they stay apart. The bounds never exceed a real distance, so a gap within reach is never
        // missed. A part still open at the smallest size counts as within reach.
        private readonly bool Settle(in ShipSolid other, float reach, ref int boxes)
        {
            var axes = new float3x3(Piece.Rotation);
            var open = new FixedList4096Bytes<float3x2>();
            open.Add(new float3x2(Piece.Center, Half()));
            while (open.Length > 0)
            {
                var (center, half) = (open[^1].c0, open[^1].c1);
                open.Length--;
                boxes++;
                var sides = new float3x3(axes.c0 * half.x, axes.c1 * half.y, axes.c2 * half.z);
                if (Nearest(center, sides) > 0 || other.Nearest(center, sides) > reach)
                {
                    continue;
                }
                if (math.cmax(half) < Fine)
                {
                    return true;
                }
                var step = Halve(ref half, sides);
                // The nearer half is searched first.
                var nearer = other.Distance(center + step) <= other.Distance(center - step) ? 1 : -1;
                open.Add(new float3x2(center - nearer * step, half));
                open.Add(new float3x2(center + nearer * step, half));
            }
            return false;
        }
    }
}
