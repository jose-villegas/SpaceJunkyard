using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // One byte, so a piece has room for its join.
    internal enum ClayShape : byte
    {
        Booster,
        Tank,
        Collector,
        Hold,
        LargeHold,
        Beam
    }

    internal struct ClayPiece
    {
        // Half width and depth of the dip that each band of a hold lies in. Wider than the grid of the clay, so it bends
        // smoothly and needs few vertices. The shader draws a fine groove in its middle.
        private const float DipWidth = 0.125f;
        private const float DipDepth = 0.03f;
        // How far from the middle of its band a dip is half as deep as there.
        private const float HalfDip = 0.0676f;
        // No distance may change faster than the point moves. On the slopes of a dip it would, by up to this much.
        private const float DipSlope = 1.07f;
        // Keeps rounding from putting a point on the wrong side of a surface.
        private const float Clear = 0.00001f;
        // Beams have a raised band every this far along them, at both ends too.
        internal const float BandStep = 0.55f;
        // Inner half size and corner radius of a beam's bar and of each band.
        private static readonly float4 Bar = new(1.1f, 0.06f, 0.06f, 0.09f);
        private static readonly float4 Band = new(0.03f, 0.14f, 0.14f, 0.06f);
        // Middle and corner radius of the space cut out of a collector, and its inner half size. Open at the top, with a
        // floor above the middle.
        private static readonly float4 Bowl = new(0, 0.36f, 0, 0.06f);
        private static readonly float3 BowlBlock = new(0.12f, 0.2f, 0.28f);

        internal float3 Center;
        internal ClayShape Shape;
        // Crisp against everything, whatever the other side prefers.
        internal bool Hard;
        internal quaternion Rotation;

        // A collector's bowl and the dips round a hold are taken out of the rounded box. They only take clay away, so the box
        // still bounds every shape.
        internal readonly float Distance(float3 point)
        {
            var p = Local(point);
            return Shape switch
            {
                ClayShape.Booster => math.min(Core(p), Collar(p)),
                ClayShape.Collector => math.max(Rounded(p), -RoundedBlock(p - Bowl.xyz, BowlBlock, Bowl.w)),
                ClayShape.Hold => Dipped(p, math.abs(math.abs(p.x) - 0.25f)),
                ClayShape.LargeHold => Dipped(p, math.abs(p.x - 0.55f * math.clamp(math.round(p.x / 0.55f), -1, 1))),
                ClayShape.Beam => Beam(p),
                _ => Rounded(p)
            };
        }

        // The dips go round the crate's long sides, never into its ends. Band is how far the middle of the nearest one is.
        private readonly float Dipped(float3 p, float band)
        {
            var dip = math.saturate(1 - band * band / (DipWidth * DipWidth));
            var sides = Rounded(new float3(0, p.yz));
            return math.max(Rounded(p), (sides + DipDepth * dip * dip) / DipSlope);
        }

        // Never more than the distance from any point of a box. The columns are half its sides.
        internal readonly float Nearest(float3 center, float3x3 sides)
        {
            if (Shape == ClayShape.Beam)
            {
                return BeamNearest(center, sides);
            }
            var corner = Corner(center, sides);
            var radius = math.sqrt(math.lengthsq(sides.c0) + math.lengthsq(sides.c1) + math.lengthsq(sides.c2));
            return Shape switch
            {
                ClayShape.Booster => math.min(Core(corner), Collar(Local(center)) - radius),
                ClayShape.Tank => Rounded(corner),
                // Cuts only take clay away, and no point of the box comes closer than its middle less the radius. Exact for
                // a single point, so a bowl or a dip is never mistaken for clay.
                _ => math.max(Rounded(corner), Distance(center) - radius)
            };
        }

        // As close to the middle of the piece as the box can come along each axis. All shapes but the collar only grow
        // away from there.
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

        // The bands come and go along a beam, but the bar and each band only grow away from their own middle. So each
        // takes its own corner, and for a point this is the beam's exact distance.
        private readonly float BeamNearest(float3 center, float3x3 sides)
        {
            var local = Local(center);
            var spread = Spread(sides);
            var nearest = RoundedBlock(math.max(math.abs(local) - spread, 0), Bar.xyz, Bar.w);
            for (var band = -2; band <= 2; band++)
            {
                var p = math.abs(local - new float3(BandStep * band, 0, 0)) - spread;
                nearest = math.min(nearest, RoundedBlock(math.max(p, 0), Band.xyz, Band.w));
            }
            return nearest;
        }

        private readonly float Rounded(float3 p)
        {
            if (Shape == ClayShape.Tank)
            {
                p.x -= math.clamp(p.x, -0.22f, 0.22f);
                return math.length(p) - 0.55f;
            }
            var block = Block();
            return RoundedBlock(p, block.xyz, block.w);
        }

        // Rounded cylinder along the thrust axis, with a raised exhaust collar.
        private static float Core(float3 p)
        {
            var q = new float2(math.abs(p.x) - 0.95f, math.length(p.yz) - 0.22f);
            return math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - 0.39f;
        }

        private static float Collar(float3 p)
        {
            return math.length(new float2(p.x - 0.89f, math.length(p.yz) - 0.54f)) - 0.115f;
        }

        // Convex parts that make up the piece between them. What fills the rounded corners of a collector's bowl is not
        // convex, so its last part is a box around that. The dips of a hold count as clay, so a part laid across a band
        // holds on as it would beside it. Two holds share that allowance: see HalfFilled.
        internal readonly int Parts()
        {
            return Shape switch
            {
                ClayShape.Booster => 2,
                ClayShape.Collector or ClayShape.Beam => 6,
                _ => 1
            };
        }

        internal readonly SolidPart Part(int index)
        {
            var block = Block();
            var whole = new SolidPart { Inner = block.xyz, Radius = block.w };
            switch (Shape)
            {
                // The core fills the middle of the collar, so the collar counts as a disc.
                case ClayShape.Booster:
                    return index == 0
                        ? new SolidPart { Inner = new float3(0.95f, 0, 0), Disc = 0.22f, Radius = 0.39f }
                        : new SolidPart { Center = new float3(0.89f, 0, 0), Disc = 0.54f, Radius = 0.115f };
                case ClayShape.Tank:
                    return new SolidPart { Inner = new float3(0.22f, 0, 0), Radius = 0.55f };
                case ClayShape.Collector:
                    return CollectorPart(whole, index);
                case ClayShape.Beam:
                    return index == 0
                        ? new SolidPart { Inner = Bar.xyz, Radius = Bar.w }
                        : new SolidPart { Center = new float3(BandStep * (index - 3), 0, 0), Inner = Band.xyz, Radius = Band.w };
            }
            return whole;
        }

        internal readonly bool Banded => Shape is ClayShape.Hold or ClayShape.LargeHold;

        // Convex parts of a hold with its dips only half filled: a crate half a dip smaller all round, and the full crate
        // before, between and after the bands. They hold all of its clay and reach at most half a dip past it.
        internal readonly int HalfFilledParts()
        {
            return Shape == ClayShape.Hold ? 4 : 5;
        }

        internal readonly SolidPart HalfFilled(int index)
        {
            var whole = Part(0);
            if (index == 0)
            {
                whole.Radius -= DipDepth / 2;
                return whole;
            }
            var (step, last) = (Shape == ClayShape.Hold ? 0.5f : 0.55f, HalfFilledParts() - 1);
            var end = whole.Inner.x + whole.Radius;
            // The bands before and after this part of the crate.
            var before = (index - 1 - last / 2f) * step + HalfDip;
            var after = (index - last / 2f) * step - HalfDip;
            return whole.Slab(0, new float2(index == 1 ? -end : before, index == last ? end : after));
        }

        // The floor, the four walls and the box around the bowl's corners.
        private static SolidPart CollectorPart(in SolidPart whole, int index)
        {
            var bowl = BowlBlock + Bowl.w;
            var floor = Bowl.y - bowl.y;
            var top = whole.Inner + whole.Radius;
            if (index == 0)
            {
                return whole.Slab(1, new float2(-top.y, floor));
            }
            if (index == 5)
            {
                var half = (top.y - floor) / 2;
                return new SolidPart
                {
                    Center = new float3(0, floor + half, 0), Inner = new float3(bowl.x, half, bowl.z), Hollow = true
                };
            }
            var axis = index < 3 ? 0 : 2;
            var wall = new float2(bowl[axis], top[axis]);
            return whole.Slab(axis, index % 2 == 0 ? wall : -wall.yx);
        }

        // Whether a box in a collector's bowl can hold any of the collector. If so, the box gets the plane beyond which
        // that lies: the bowl's corner bends away from it by the square of the size of the box only.
        internal readonly bool Fills(ref SolidPart box)
        {
            // Nothing of the box stands above the rounded rim.
            var low = box.Center.y - box.Inner.y;
            var top = math.min(box.Center.y + box.Inner.y, Rim(math.abs(box.Center) - box.Inner));
            box.Center.y = (low + top) / 2;
            box.Inner.y = (top - low) / 2;
            var local = box.Center - Bowl.xyz;
            var middle = math.abs(local) - BowlBlock;
            if (top < low || math.length(math.max(middle + box.Inner, 0)) < Bowl.w)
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
                ? (Bowl.w * Bowl.w - rest + length * length - math.lengthsq(box.Inner)) / (2 * length) +
                    math.dot(box.Out, Bowl.xyz) + math.dot(math.abs(box.Out), BowlBlock)
                : 0;
            return true;
        }

        // The nearest point just past the corner of the bowl, and below the rim.
        internal readonly float3 OutOfBowl(float3 point)
        {
            var local = Local(point);
            var way = math.max(math.abs(local - Bowl.xyz) - BowlBlock, 0);
            var step = math.max(Bowl.w + Clear - math.length(way), 0) * math.normalizesafe(way);
            local += step * math.select(-1, 1, local >= Bowl.xyz);
            local.y = math.min(local.y, Rim(math.abs(local)) - Clear);
            return Center + math.rotate(Rotation, local);
        }

        // How high a collector stands here, across and along it.
        private readonly float Rim(float3 p)
        {
            var block = Block();
            var over = math.max(p.xz - block.xz, 0);
            return block.y + math.sqrt(math.max(block.w * block.w - math.lengthsq(over), 0));
        }

        // A square bar 0.3 thick and five bands 0.4 across, 2.38 from end to end.
        private static float Beam(float3 p)
        {
            var bar = RoundedBlock(p, Bar.xyz, Bar.w);
            p.x -= BandStep * math.clamp(math.round(p.x / BandStep), -2, 2);
            return math.min(bar, RoundedBlock(p, Band.xyz, Band.w));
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

        // How far the surface reaches from the middle in this direction. The collar of a booster is on one end only.
        internal readonly float Extent(float3 direction)
        {
            var local = math.rotate(math.conjugate(Rotation), direction);
            var axis = math.abs(local);
            var across = math.length(axis.yz);
            var block = Block();
            return Shape switch
            {
                ClayShape.Booster => math.max(0.95f * axis.x + 0.22f * across + 0.39f, 0.89f * local.x + 0.54f * across + 0.115f),
                ClayShape.Tank => 0.22f * axis.x + 0.55f,
                _ => math.dot(axis, block.xyz) + block.w
            };
        }

        // Radius of a ball around the middle that holds the whole piece, as its box does.
        internal readonly float Bound()
        {
            return math.length(Size());
        }

        // The same box along the piece's own axes.
        internal readonly float3 Size()
        {
            var block = Block();
            return Shape switch
            {
                ClayShape.Booster => new float3(1.34f, 0.655f, 0.655f),
                ClayShape.Tank => new float3(0.77f, 0.55f, 0.55f),
                _ => block.xyz + block.w
            };
        }

        // Distance from the ship's origin to the far end of a capsule around the piece.
        internal readonly float Reach()
        {
            var block = Block();
            var (spine, thickness) = Shape switch
            {
                ClayShape.Booster => (0.95f, 0.655f),
                ClayShape.Tank => (0.22f, 0.55f),
                _ => (block.x, math.length(block.yz) + block.w)
            };
            var axis = math.rotate(Rotation, new float3(spine, 0, 0));
            return math.max(math.length(Center + axis), math.length(Center - axis)) + thickness;
        }

        // Bit for bit the same piece.
        internal readonly bool Same(in ClayPiece other)
        {
            return math.all(math.asuint(Center) == math.asuint(other.Center)) && Shape == other.Shape &&
                Hard == other.Hard && math.all(math.asuint(Rotation.value) == math.asuint(other.Rotation.value));
        }

        // Whether a point on the surface is on one of the long rounded edges of a hold, which its bands go round.
        internal readonly bool OnBandedEdge(float3 point)
        {
            if (!Banded)
            {
                return false;
            }
            var past = math.abs(Local(point)).yz - Block().yz;
            return math.all(past > -DipDepth);
        }

        internal static float RoundedBlock(float3 p, float3 inner, float radius)
        {
            var q = math.abs(p) - inner;
            return math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - radius;
        }

        // Inner half size and corner radius. Holds are crates with tight corners, in the same boxes as the rounder holds
        // that came before. A beam's is the box around it, which its end bands fill.
        private readonly float4 Block()
        {
            return Shape switch
            {
                ClayShape.Collector => new float4(0.16f, 0.1f, 0.3f, 0.16f),
                ClayShape.Hold => new float4(0.56f, 0.34f, 0.46f, 0.16f),
                ClayShape.Beam => new float4(1.13f, 0.14f, 0.14f, 0.06f),
                _ => new float4(0.93f, 0.48f, 0.68f, 0.16f)
            };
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
        private const float HullReach = 2.7f;

        internal static readonly float3 HullCenter = new(-0.12f, -0.14f, 0);
        internal static readonly float4 HullBlock = new(1.34f, 0.095f, 0.46f, 0.81f);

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
            return math.min(distance, next) - overlap * overlap / math.max(4 * blend, 0.00001f);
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

        internal readonly float3 Normal(float3 point)
        {
            var step = new float3(NormalStep, 0, 0);
            var gradient = new float3(
                Distance(point + step) - Distance(point - step),
                Distance(point + step.yxz) - Distance(point - step.yxz),
                Distance(point + step.yzx) - Distance(point - step.yzx));
            return math.normalizesafe(gradient, new float3(0, 1, 0));
        }

        // UV0 carries the closest brush's local position. Signed coverage selects its paint. Where soft and hard pieces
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
            return new float4(closest.Local(point), closest.Shape == ClayShape.Booster ? weight : -weight);
        }

        private readonly float Hull(float3 p)
        {
            return _noHull ? float.MaxValue : ClayPiece.RoundedBlock(p - HullCenter, HullBlock.xyz, HullBlock.w);
        }
    }
}
