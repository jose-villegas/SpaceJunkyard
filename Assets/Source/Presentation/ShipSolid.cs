using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // A clay module or one of the fixed shapes around it, with the distance to its surface.
    internal struct ShipSolid
    {
        // Two solids within reach by less than this may count as apart. Solids past the reach never count as within it.
        internal const float Tolerance = 0.001f;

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

        // How far a block reaches from the ship's origin in a direction.
        internal readonly float Extent(float3 direction)
        {
            var local = math.abs(math.rotate(math.conjugate(Piece.Rotation), direction));
            return math.dot(Piece.Center, direction) + math.dot(local, Block.xyz) + Block.w;
        }

        // True if two points, one in each solid, lie within reach. Counts the work it took to find them or to prove
        // that there are none.
        internal readonly bool Reaches(in ShipSolid other, float reach, ref ContactWork work)
        {
            // Never more than the real gap: no point of either box comes that close to the other solid.
            if (other.Nearest(Piece.Center, Sides()) > reach || Nearest(other.Piece.Center, other.Sides()) > reach)
            {
                return false;
            }
            // Rounding depends on which solid comes first, so that goes by the solids and not by who asks.
            return Before(other) ? Finds(other, reach, ref work) : other.Finds(this, reach, ref work);
        }

        // Any fixed order will do. Solids that tie are the same.
        private readonly bool Before(in ShipSolid other)
        {
            var (one, two) = (Key(), other.Key());
            for (var i = 0; i < 16; i++)
            {
                var (mine, theirs) = (one[i / 4][i % 4], two[i / 4][i % 4]);
                if (mine != theirs)
                {
                    return mine < theirs;
                }
            }
            return true;
        }

        private readonly float4x4 Key()
        {
            // Blocks and the first part of the catalogue count the same, as they did when the hull had no number.
            return new float4x4(new float4(Piece.Center, math.max(Piece.Part - 1, 0)), Piece.Rotation.value, Block, Disc);
        }

        private readonly bool Finds(in ShipSolid other, float reach, ref ContactWork work)
        {
            for (var i = 0; i < Parts(); i++)
            {
                var part = Part(i);
                for (var j = 0; j < other.Parts(); j++)
                {
                    var next = other.Part(j);
                    if (part.Hollow || next.Hollow
                        ? FindsHollow(part, other, next, reach, ref work)
                        : SolidPart.Meet(part, Piece, next, other.Piece, reach, ref work, out _, out _))
                    {
                        return !(IsHold() && other.IsHold()) || FindsHold(other, reach, ref work);
                    }
                }
            }
            return false;
        }

        private readonly bool IsHold()
        {
            return Block.w == 0 && Piece.Banded;
        }

        // Two holds whose boxes come within reach. Where a band of one crosses a band of the other, both dips would count
        // as clay on top of each other, so each counts only half filled.
        private readonly bool FindsHold(in ShipSolid other, float reach, ref ContactWork work)
        {
            for (var i = 0; i < Piece.HalfFilledParts(); i++)
            {
                for (var j = 0; j < other.Piece.HalfFilledParts(); j++)
                {
                    if (SolidPart.Meet(Piece.HalfFilled(i), Piece, other.Piece.HalfFilled(j), other.Piece, reach, ref work, out _, out _))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // How thick the solid is with its bowl filled: across the largest ball that fits into one of its parts.
        internal readonly float Thickness()
        {
            var thickness = 0f;
            for (var i = 0; i < FilledParts(); i++)
            {
                thickness = math.max(thickness, FilledPart(i).Thickness());
            }
            return thickness;
        }

        internal readonly int FilledParts()
        {
            return Block.w == 0 ? Piece.FilledSolids() : 1;
        }

        internal readonly SolidPart FilledPart(int index)
        {
            return Block.w == 0 ? Piece.FilledSolid(index) : Part(index);
        }

        internal readonly int Parts()
        {
            return Block.w == 0 ? Piece.Solids() : 1;
        }

        internal readonly SolidPart Part(int index)
        {
            return Block.w == 0
                ? Piece.Solid(index)
                : new SolidPart { Inner = Block.xyz, Radius = Block.w, Disc = Disc, DiscAxis = 1 };
        }

        // Splits the box around the corners of a bowl until two points in the solids lie within reach, or no box that
        // holds some of them does.
        private readonly bool FindsHollow(SolidPart part, in ShipSolid other, SolidPart next, float reach, ref ContactWork work)
        {
            var open = new FixedList4096Bytes<float3x4>();
            open.Add(new float3x4(part.Center, part.Inner, next.Center, next.Inner));
            // Where the box begins that the last split left whole. In the next pair it is the same, and still filled.
            var whole = -1;
            while (open.Length > 0)
            {
                var boxes = open[^1];
                open.Length--;
                var same = whole;
                whole = -1;
                if (same != 0 && !Takes(Piece, ref part, boxes.c0, boxes.c1) ||
                    same != 2 && !Takes(other.Piece, ref next, boxes.c2, boxes.c3) ||
                    !SolidPart.Meet(part, Piece, next, other.Piece, reach - Tolerance / 2, ref work, out var here, out var there))
                {
                    continue;
                }
                (here, there) = (Out(part, here), other.Out(next, there));
                // Most points are too far apart, which is quicker to tell than whether they are in the solids.
                if (math.distance(here, there) <= reach && Holds(part, here) && other.Holds(next, there))
                {
                    return true;
                }
                var (size, nextSize) = (part.Hollow ? math.length(part.Inner) : 0, next.Hollow ? math.length(next.Inner) : 0);
                // Points in boxes this small are as good as any other in them.
                if (size + nextSize < Tolerance / 4)
                {
                    continue;
                }
                boxes = new float3x4(part.Center, part.Inner, next.Center, next.Inner);
                var first = size >= nextSize ? 0 : 2;
                whole = 2 - first;
                var step = Halve(ref boxes[first + 1], float3x3.Scale(boxes[first + 1]));
                var middle = boxes[first];
                boxes[first] = middle - step;
                open.Add(boxes);
                boxes[first] = middle + step;
                open.Add(boxes);
            }
            return false;
        }

        // False if the piece has nothing in this box.
        private static bool Takes(in ClayPiece piece, ref SolidPart part, float3 center, float3 inner)
        {
            (part.Center, part.Inner) = (center, inner);
            return !part.Hollow || piece.Fills(ref part);
        }

        // Moves a point in the bowl out to the solid.
        private readonly float3 Out(in SolidPart part, float3 point)
        {
            return part.Hollow ? Piece.OutOfBowl(point) : point;
        }

        // A point moved out of the bowl may have missed the solid.
        private readonly bool Holds(in SolidPart part, float3 point)
        {
            return !part.Hollow || Distance(point) <= 0;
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

        // Half size of a box around the solid, along the ship's axes.
        internal readonly float3 Extents()
        {
            var sides = Sides();
            return math.abs(sides.c0) + math.abs(sides.c1) + math.abs(sides.c2);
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
    }
}
