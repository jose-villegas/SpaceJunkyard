using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    // A piece as a run of points needs it, in one place: where it is and the first shape of its part, which is all of it for
    // most parts.
    internal struct ReadyPiece
    {
        internal float3 Center;
        internal float Bound;
        // Undoes the turn of the piece.
        internal float4 Turn;
        internal float4 Block;
        internal float3 Middle;
        internal ushort Part;
        internal bool Hard;
        internal bool Plain;
        internal bool More;

        internal ReadyPiece(in ClayPiece piece)
        {
            ref readonly var row = ref PartTable.Row(piece.Part);
            (Center, Turn, Part, Hard) = (piece.Center, math.conjugate(piece.Rotation).value, piece.Part, piece.Hard);
            (Bound, Block, Middle, Plain, More) = (row.Bound, row.Block, row.Middle, row.Plain, row.More);
        }
    }

    // The distances of PartTable for four points at once, a column for each axis. Every step comes in the same order as
    // there, so the results are the same bit for bit: see PartLaneTests.
    internal static class PartLanes
    {
        // From points in the part's own space.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float4 Distance(in ReadyPiece piece, float4x3 p)
        {
            var distance = piece.Plain ? RoundedBlock(Less(p, piece.Middle), piece.Block) : First(piece.Part, p);
            return piece.More ? Rest(piece, distance, p) : distance;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float4x3 Less(float4x3 p, float3 place)
        {
            return new float4x3(p.c0 - place.x, p.c1 - place.y, p.c2 - place.z);
        }

        // As math.rotate.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float4x3 Turned(float4x3 p, float4 turn)
        {
            var x = 2 * (turn.y * p.c2 - turn.z * p.c1);
            var y = 2 * (turn.z * p.c0 - turn.x * p.c2);
            var z = 2 * (turn.x * p.c1 - turn.y * p.c0);
            return new float4x3(p.c0 + turn.w * x + (turn.y * z - turn.z * y), p.c1 + turn.w * y + (turn.z * x - turn.x * z),
                p.c2 + turn.w * z + (turn.x * y - turn.y * x));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float4 Length(float4x3 p)
        {
            return math.sqrt(p.c0 * p.c0 + p.c1 * p.c1 + p.c2 * p.c2);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float4 Melt(float4 distance, float4 next, float blend)
        {
            var shared = math.max(0, blend - math.abs(next - distance));
            return math.min(distance, next) - shared * shared / ClayField.Share(blend);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float4 RoundedBlock(float4x3 p, float4 block)
        {
            var (x, y, z) = (math.abs(p.c0) - block.x, math.abs(p.c1) - block.y, math.abs(p.c2) - block.z);
            var inside = math.min(math.max(math.max(x, y), z), 0);
            return Length(new float4x3(math.max(x, 0), math.max(y, 0), math.max(z, 0))) + inside - block.w;
        }

        private static float4 First(int part, in float4x3 p)
        {
            return Measure(PartTable.Shape(PartTable.Row(part).FirstShape), p);
        }

        private static float4 Rest(in ReadyPiece piece, float4 distance, in float4x3 p)
        {
            ref readonly var row = ref PartTable.Row(piece.Part);
            for (var dent = row.FirstDent; dent < row.FirstDent + row.Dents; dent++)
            {
                distance = math.max(distance, Pressed(PartTable.Dent(dent), p, piece.Block));
            }
            for (var next = row.FirstShape + 1; next < row.FirstShape + row.Shapes; next++)
            {
                ref readonly var shape = ref PartTable.Shape(next);
                var (sign, own) = (shape.Cuts ? -1f : 1f, Measure(shape, p));
                distance = sign * (shape.Soft > 0 ? Melt(sign * distance, own, shape.Soft) : math.min(sign * distance, own));
            }
            return distance;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float4 Measure(in TableShape shape, float4x3 p)
        {
            p = Less(p, shape.Place);
            if (shape.Copied)
            {
                p[shape.Axis] = Fold(p[shape.Axis], shape.Gap, shape.Low, shape.Half);
            }
            if (shape.Disc + shape.Ring == 0)
            {
                return RoundedBlock(p, new float4(shape.Inner, shape.Round));
            }
            var along = math.abs(p.c0) - shape.Inner.x;
            var across = math.abs(math.sqrt(p.c1 * p.c1 + p.c2 * p.c2) - shape.Ring) - shape.Disc;
            var (x, y) = (math.max(along, 0), math.max(across, 0));
            return math.sqrt(x * x + y * y) + math.min(math.max(along, across), 0) - shape.Round;
        }

        private static float4 Pressed(in PartDent dent, in float4x3 p, float4 around)
        {
            var x = p.c0 - dent.Place;
            x = dent.Copies > 1 ? Fold(x, dent.Step, -(dent.Copies / 2), dent.Copies % 2 == 0 ? 0.5f : 0) : x;
            var slope = math.max(math.abs(x) - dent.Flat, 0) / dent.Soft;
            var depth = math.saturate(1 - slope * slope);
            return (RoundedBlock(new float4x3(0, p.c1, p.c2), around) + dent.Depth * depth * depth) / dent.Slope;
        }

        // To the nearest copy.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float4 Fold(float4 x, float gap, float low, float half)
        {
            return x - gap * (math.clamp(math.round(x / gap - half), low, -low - 2 * half) + half);
        }
    }
}
