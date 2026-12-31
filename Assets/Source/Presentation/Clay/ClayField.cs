using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Clay
{
    internal struct ClayPiece
    {
        // Keeps rounding from putting a point on the wrong side of a surface.
        private const float Clear = 0.00001f;

        internal float3 Center;
        // Its place in PartTable.
        internal ushort Part;
        // Crisp against everything, whatever the other side prefers.
        internal bool Hard;
        internal quaternion Rotation;

        internal readonly float Distance(float3 point)
        {
            return PartTable.Distance(Part, Local(point));
        }

        // Never more than the distance from any point of a box. The columns are half its sides.
        internal readonly float Nearest(float3 center, float3x3 sides)
        {
            var radius = math.sqrt(math.lengthsq(sides.c0) + math.lengthsq(sides.c1) + math.lengthsq(sides.c2));
            return PartTable.Nearest(Part, Local(center), Spread(sides), radius);
        }

        // As close to the middle of the piece as the box can come along each axis. A block only grows away from there.
        internal readonly float3 Corner(float3 center, float3x3 sides)
        {
            return math.max(math.abs(Local(center)) - Spread(sides), 0);
        }

        // Half the box along the piece's own axes.
        private readonly float3 Spread(float3x3 sides)
        {
            var local = math.mul(math.transpose(new float3x3(Rotation)), sides);
            return math.abs(local.c0) + math.abs(local.c1) + math.abs(local.c2);
        }

        // Convex parts that hold all of its clay between them. Dents count as clay, so a part laid across a band holds on as
        // it would beside it. Two parts with dents share that allowance: see HalfFilled.
        internal readonly int Solids()
        {
            return PartTable.Row(Part).Solids;
        }

        internal readonly SolidPart Solid(int index)
        {
            return PartTable.Solid(PartTable.Row(Part).FirstSolid + index);
        }

        // The same with a bowl counted as filled: the block that it was cut out of.
        internal readonly int FilledSolids()
        {
            return Bowled ? 1 : Solids();
        }

        internal readonly SolidPart FilledSolid(int index)
        {
            var block = PartTable.Row(Part).Block;
            return Bowled ? new SolidPart { Inner = block.xyz, Radius = block.w } : Solid(index);
        }

        // The box in the bowl is the last of the solids.
        private readonly bool Bowled => Solid(Solids() - 1).Hollow;

        internal readonly bool Banded => PartTable.Row(Part).Halves > 0;

        // The same with the dents only half filled. They hold all of the clay and reach at most half a dent past it.
        internal readonly int HalfFilledParts()
        {
            return PartTable.Row(Part).Halves;
        }

        internal readonly SolidPart HalfFilled(int index)
        {
            return PartTable.Solid(PartTable.Row(Part).FirstHalf + index);
        }

        // Whether a box in a bowl can hold any of the clay around it. If so, the box gets the plane beyond which
        // that lies: the bowl's corner bends away from it by the square of the size of the box only.
        internal readonly bool Fills(ref SolidPart box)
        {
            // Nothing of the box stands above the rounded rim.
            var low = box.Center.y - box.Inner.y;
            var top = math.min(box.Center.y + box.Inner.y, Rim(math.abs(box.Center) - box.Inner));
            box.Center.y = (low + top) / 2;
            box.Inner.y = (top - low) / 2;
            ref readonly var row = ref PartTable.Row(Part);
            var local = box.Center - row.Bowl.xyz;
            var middle = math.abs(local) - row.BowlBlock;
            if (top < low || math.length(math.max(middle + box.Inner, 0)) < row.Bowl.w)
            {
                return false;
            }
            // Only the axes along which all of the box is out in the corner turn the plane.
            var outer = middle >= box.Inner;
            var way = math.select(0, middle, outer);
            var length = math.length(way);
            var rest = math.lengthsq(math.select(math.max(middle + box.Inner, 0), 0, outer));
            box.Out = math.normalizesafe(way) * math.select(-1, 1, local >= 0);
            box.Past = length > 0
                ? (row.Bowl.w * row.Bowl.w - rest + length * length - math.lengthsq(box.Inner)) / (2 * length) +
                    math.dot(box.Out, row.Bowl.xyz) + math.dot(math.abs(box.Out), row.BowlBlock)
                : 0;
            return true;
        }

        // The nearest point just past the corner of the bowl, and below the rim.
        internal readonly float3 OutOfBowl(float3 point)
        {
            ref readonly var row = ref PartTable.Row(Part);
            var local = Local(point);
            var way = math.max(math.abs(local - row.Bowl.xyz) - row.BowlBlock, 0);
            var step = math.max(row.Bowl.w + Clear - math.length(way), 0) * math.normalizesafe(way);
            local += step * math.select(-1, 1, local >= row.Bowl.xyz);
            local.y = math.min(local.y, Rim(math.abs(local)) - Clear);
            return Center + math.rotate(Rotation, local);
        }

        // How high the rim of a bowl stands here, across and along it.
        private readonly float Rim(float3 p)
        {
            var block = PartTable.Row(Part).Block;
            var over = math.max(p.xz - block.xz, 0);
            return block.y + math.sqrt(math.max(block.w * block.w - math.lengthsq(over), 0));
        }

        internal readonly float3 Local(float3 point)
        {
            return math.rotate(math.conjugate(Rotation), point - Center);
        }

        // Half size of the box around the piece, along the ship's axes.
        internal readonly float3 Extents()
        {
            var size = Size();
            var axes = new float3x3(Rotation);
            return math.abs(axes.c0) * size.x + math.abs(axes.c1) * size.y + math.abs(axes.c2) * size.z;
        }

        // How far the surface reaches from the middle in this direction.
        internal readonly float Extent(float3 direction)
        {
            return PartTable.Extent(Part, math.rotate(math.conjugate(Rotation), direction));
        }

        // Radius of a ball around the middle that holds the whole piece, as its box does.
        internal readonly float Bound()
        {
            return PartTable.Row(Part).Bound;
        }

        // The same box along the piece's own axes.
        internal readonly float3 Size()
        {
            return PartTable.Row(Part).Size;
        }

        // Distance from the ship's origin to the far end of a capsule around the piece.
        internal readonly float Reach()
        {
            ref readonly var row = ref PartTable.Row(Part);
            var axis = math.rotate(Rotation, new float3(row.Spine, 0, 0));
            return math.max(math.length(Center + axis), math.length(Center - axis)) + row.Thickness;
        }

        // Bit for bit the same piece.
        internal readonly bool Same(in ClayPiece other)
        {
            return math.all(math.asuint(Center) == math.asuint(other.Center)) && Part == other.Part &&
                Hard == other.Hard && math.all(math.asuint(Rotation.value) == math.asuint(other.Rotation.value));
        }

        // Whether a point on the surface is on one of the long rounded edges that a pressed band goes round.
        internal readonly bool OnBandedEdge(float3 point)
        {
            ref readonly var row = ref PartTable.Row(Part);
            return row.Halves > 0 && math.all(math.abs(Local(point)).yz - row.Block.yz > -row.DentDepth);
        }

        internal static float RoundedBlock(float3 p, float3 inner, float radius)
        {
            var q = math.abs(p) - inner;
            return math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - radius;
        }
    }

    // A value snapshot lets the next edit proceed while Burst meshes the previous one.
    internal struct ClayField
    {
        // A column of the brushes each, and all fit the list of pieces. The command hull is always present and takes no slot.
        internal const int MaxPieces = ShipBlueprint.MaxParts - 1;
        // How far apart the points are that a normal compares.
        internal const float NormalStep = 0.018f;
        // More than enough for what single precision loses across the workspace.
        internal const float Rounding = 0.001f;

        // Around the hull with its cabin, fin and antenna, from the ship's origin.
        internal const float HullReach = 2.7f;

        internal FixedList4096Bytes<ClayPiece> Pieces;
        // How far soft pieces flow into each other and the hull.
        internal float Blend;
        // Set where the hull is too far away to make a difference.
        private bool _clearOfHull;
        // A part on its own, as on its picture in the tray.
        private bool _noHull;

        // Only this piece, painted all over as it is where it stands clear of the hull.
        internal static ClayField Lone(in ClayPiece piece)
        {
            var field = new ClayField { _noHull = true };
            field.Pieces.Add(piece);
            return field;
        }

        // The hull is one block. The table takes no other.
        internal static float3 HullCenter
        {
            get { return PartTable.Row(PartTable.Hull).Middle; }
        }

        internal static float4 HullBlock
        {
            get { return PartTable.Row(PartTable.Hull).Block; }
        }

        internal bool HasHull
        {
            get { return !_noHull; }
        }

        // Set where the hull is too far away to make a difference, as near fields are.
        internal bool ClearOfHull
        {
            get { return _clearOfHull; }
        }

        // The pieces that differ, bit for bit, from those in the same places before. All of them if anything else did.
        internal readonly PartSet Moved(in ClayField before)
        {
            if (math.asuint(Blend) != math.asuint(before.Blend) || _clearOfHull != before._clearOfHull ||
                _noHull != before._noHull)
            {
                return ~new PartSet();
            }
            var moved = new PartSet();
            // Pieces that went from the end count too.
            for (var i = 0; i < math.max(Pieces.Length, before.Pieces.Length); i++)
            {
                if (i >= before.Pieces.Length || i >= Pieces.Length || !Pieces[i].Same(before.Pieces[i]))
                {
                    moved.Add(i);
                }
            }
            return moved;
        }

        // The field that Near made with these pieces kept: the same, bit for bit.
        internal readonly ClayField Subset(in PartSet kept, bool clearOfHull)
        {
            var near = new ClayField { Blend = Blend, _noHull = _noHull, _clearOfHull = clearOfHull };
            for (var i = kept.Next(-1); i < Pieces.Length; i = kept.Next(i))
            {
                near.Pieces.Add(Pieces[i]);
            }
            return near;
        }

        // Bit for bit the same field, so every distance, normal and paint in it is the same too.
        internal readonly bool Same(in ClayField other)
        {
            if (math.asuint(Blend) != math.asuint(other.Blend) || _clearOfHull != other._clearOfHull ||
                _noHull != other._noHull || Pieces.Length != other.Pieces.Length)
            {
                return false;
            }
            for (var i = 0; i < Pieces.Length; i++)
            {
                if (!Pieces[i].Same(other.Pieces[i]))
                {
                    return false;
                }
            }
            return true;
        }

        // The same, bit for bit, as the least of the melted soft pieces and the hard ones, but a piece is only measured if
        // its bounds come close enough to matter. Soft clay melts in only within a blend of what melted before, and the
        // melt never grows, so a hard piece farther than both cannot be the nearest.
        internal readonly float Distance(float3 point)
        {
            var distance = _clearOfHull ? float.MaxValue : Hull(point);
            var hard = float.MaxValue;
            for (var i = 0; i < Pieces.Length; i++)
            {
                var piece = Pieces[i];
                var beyond = math.distance(point, piece.Center) - piece.Bound() - Rounding;
                if (piece.Hard)
                {
                    if (beyond < math.min(hard, distance))
                    {
                        hard = math.min(hard, piece.Distance(point));
                    }
                }
                else if (beyond < distance + Blend)
                {
                    distance = Melt(distance, piece.Distance(point), Blend);
                }
            }
            return math.min(distance, hard);
        }

        // Only the pieces that make a difference within this radius. Distances, normals and paint there stay the same to
        // the last bit, so nobody can tell which pieces were left out.
        internal readonly ClayField Near(float3 center, float radius)
        {
            return Near(center, radius, out _);
        }

        // Kept holds the place in this field of each piece that stayed. A near field can be made nearer still: one that is
        // clear of the hull stays clear of it.
        internal readonly ClayField Near(float3 center, float radius, out PartSet kept)
        {
            return Near(center, radius, out kept, out _, out _);
        }

        // Nearest is how far the nearest soft and the nearest hard piece are from the center, and soft the place of the
        // first nearest soft one, or -1.
        internal readonly ClayField Near(float3 center, float radius, out PartSet kept, out float2 nearest, out int soft)
        {
            nearest = new float2(float.MaxValue);
            soft = -1;
            // From the center to each piece. Room for exactly MaxPieces.
            var distances = new FixedList512Bytes<float>();
            for (var i = 0; i < Pieces.Length; i++)
            {
                var kind = Pieces[i].Hard ? 1 : 0;
                var away = Pieces[i].Distance(center);
                distances.Add(away);
                soft = kind == 0 && away < nearest[0] ? i : soft;
                nearest[kind] = math.min(nearest[kind], away);
            }
            // No distance changes faster than the point moves, so two of them never close in by more than this.
            var room = 2 * radius + Rounding;
            var near = new ClayField { Blend = Blend, _noHull = _noHull, _clearOfHull = _clearOfHull };
            var melting = new PartSet();
            var painting = new PartSet();
            var distance = _clearOfHull ? float.MaxValue : Hull(center);
            for (var i = 0; i < Pieces.Length; i++)
            {
                var hard = Pieces[i].Hard;
                var next = distances[i];
                if (next <= nearest[hard ? 1 : 0] + room)
                {
                    painting.Add(i);
                }
                if (hard || next - distance >= Blend + room)
                {
                    continue;
                }
                if (distance - next >= Blend + room)
                {
                    // This piece stands clear of everything that melted together before it.
                    near._clearOfHull = true;
                    melting = new PartSet();
                }
                melting.Add(i);
                distance = Melt(distance, next, Blend);
            }
            // Where hard clay stands clear in front of all that melts, only hard clay shows. Where a hard piece lies clear
            // behind the melt, it neither shows nor paints; but with no soft piece to paint instead, the nearest stays.
            var covered = distance - nearest[1] > room;
            near._clearOfHull |= covered;
            var close = melting | painting;
            kept = new PartSet();
            for (var i = close.Next(-1); i < Pieces.Length; i = close.Next(i))
            {
                if (Pieces[i].Hard ? soft < 0 || distances[i] - distance <= room : !covered)
                {
                    kept.Add(i);
                    near.Pieces.Add(Pieces[i]);
                }
            }
            return near;
        }

        // Whether Near leaves out the piece in this place wherever the others are: farther than the nearest of its kind by
        // more than the room, so it neither paints nor moves which piece does, and if soft, farther by the room and a
        // blend than the melt can be when its turn comes, so it never melts in. The melt never rises above the hull, nor
        // above any soft piece listed earlier, melted in or not. Then the piece can come, go or move without changing
        // what Near makes. Nearest and soft are what Near gave with the piece where it was; the nearest soft piece, being
        // nearer, cannot be one that this holds for.
        internal readonly bool Leaves(in ClayPiece piece, int place, float3 center, float radius, float2 nearest, int soft)
        {
            var room = 2 * radius + Rounding;
            var next = piece.Distance(center);
            var melt = soft >= 0 && soft < place ? math.min(Hull(center), nearest.x) : Hull(center);
            return next > nearest[piece.Hard ? 1 : 0] + room && (piece.Hard || next - melt >= Blend + room);
        }

        // Grows with both distances, so the least of each gives the least result.
        internal static float Melt(float distance, float next, float blend)
        {
            var overlap = math.max(0, blend - math.abs(next - distance));
            return math.min(distance, next) - overlap * overlap / Share(blend);
        }

        // What the square of an overlap is divided by. Never nothing, for clay that does not melt.
        internal static float Share(float blend)
        {
            return math.max(4 * blend, 0.00001f);
        }

        // A sphere around the ship's origin that holds all of the clay, the seams included.
        internal readonly float Reach()
        {
            var reach = HullReach;
            foreach (var piece in Pieces)
            {
                reach = math.max(reach, piece.Reach() + Margin(piece));
            }
            return reach;
        }

        // Room that the piece needs around it for the clay that swells into a seam.
        internal readonly float Margin(in ClayPiece piece)
        {
            return piece.Hard ? 0 : Blend;
        }

        // ClayRun works out the same for the mesh, faster.
        internal readonly float3 Normal(float3 point)
        {
            var step = new float3(NormalStep, 0, 0);
            var gradient = new float3(
                Distance(point + step) - Distance(point - step),
                Distance(point + step.yxz) - Distance(point - step.yxz),
                Distance(point + step.yzx) - Distance(point - step.yzx));
            return math.normalizesafe(gradient, new float3(0, 1, 0));
        }

        // The closest brush's local position and how much of its paint shows. Where soft and hard pieces
        // mix, each surface only takes paint from its own kind. A ship of one kind fades around every seam, as it always did.
        internal readonly float4 PaintCoordinates(float3 point)
        {
            return PaintCoordinates(point, out _);
        }

        // Owner is the place of that brush in this field, or -1 without pieces.
        internal readonly float4 PaintCoordinates(float3 point, out int owner)
        {
            var soft = -1;
            var hard = -1;
            var nearestSoft = float.MaxValue;
            var nearestHard = float.MaxValue;
            var hull = Hull(point);
            // Soft pieces melt together in the order they are listed, as they do for Distance.
            var melted = _clearOfHull ? float.MaxValue : hull;
            for (var i = 0; i < Pieces.Length; i++)
            {
                var piece = Pieces[i];
                var distance = piece.Distance(point);
                melted = piece.Hard ? melted : Melt(melted, distance, Blend);
                if (piece.Hard && distance < nearestHard)
                {
                    nearestHard = distance;
                    hard = i;
                }
                else if (!piece.Hard && distance < nearestSoft)
                {
                    nearestSoft = distance;
                    soft = i;
                }
            }
            var crisp = nearestSoft == float.MaxValue ||
                nearestHard < float.MaxValue && nearestHard < melted;
            owner = crisp ? hard : soft;
            var closest = owner < 0 ? default : Pieces[owner];
            var nearest = crisp ? nearestHard : nearestSoft;
            var weight = math.saturate(0.5f + 3 * (hull - nearest));
            return new float4(closest.Local(point), weight);
        }

        private readonly float Hull(float3 p)
        {
            return _noHull ? float.MaxValue : PartTable.Distance(PartTable.Hull, p);
        }
    }
}
