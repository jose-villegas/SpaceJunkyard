using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // Which pieces hold on to the hull, directly or through each other. A piece is only ever compared with the pieces
    // whose bounds come within reach of its own, and each pair only once.
    internal struct ShipAttachment
    {
        private const float Contact = 0.01f;
        // Room on top of box bounds that never exceed the real gap, so pruning with them never drops a pair that
        // could touch.
        private const float Slack = 0.05f;

        internal int Boxes;
        internal int Pairs;
        internal ContactWork Contacts;
        private ClayField _field;
        // The pieces near each piece, one run after another, from the lowest place up.
        private NativeList<int> _starts;
        private NativeList<int> _near;
        private NativeHashMap<int, bool> _met;

        internal ShipAttachment(in ClayField field)
        {
            Boxes = 0;
            Pairs = 0;
            Contacts = default;
            _field = field;
            var count = field.Pieces.Length;
            _starts = new NativeList<int>(count + 1, Allocator.Temp);
            _near = new NativeList<int>(8 * count, Allocator.Temp);
            _met = new NativeHashMap<int, bool>(8 * count, Allocator.Temp);
            var extents = new NativeArray<float3>(count, Allocator.Temp);
            for (var i = 0; i < count; i++)
            {
                extents[i] = field.Pieces[i].Extents();
            }
            for (var i = 0; i < count; i++)
            {
                _starts.Add(_near.Length);
                var a = field.Pieces[i];
                for (var j = 0; j < count; j++)
                {
                    var b = field.Pieces[j];
                    if (j != i && Apart(a.Center, extents[i], b.Center, extents[j]) <= Reach(a, b) + Slack)
                    {
                        _near.Add(j);
                    }
                }
            }
            _starts.Add(_near.Length);
        }

        // The parts of a design that do not reach the hull, at once.
        internal static PartSet Loose(ShipBlueprint blueprint)
        {
            using var attached = new NativeReference<PartSet>(Allocator.TempJob);
            new AttachJob { Field = ShipClay.Build(blueprint), Attached = attached }.Run();
            return Loose(blueprint, attached.Value);
        }

        // The parts of the design whose pieces are not among those that reach the hull.
        internal static PartSet Loose(ShipBlueprint blueprint, PartSet attached)
        {
            var loose = new PartSet();
            var piece = 0;
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                if (ShipClay.IsPiece(blueprint.Parts[i]) && !attached.Contains(piece++))
                {
                    loose.Add(i);
                }
            }
            return loose;
        }

        // Soft pieces that hold each other form a group with one surface. A hard piece stands alone. Starting from the
        // hull, groups and hard pieces then hold each other in any order. The pieces left out neither hold nor are held. Those
        // known to be attached are not looked at again.
        internal PartSet Attach(PartSet without = default, PartSet known = default)
        {
            var soft = new PartSet();
            var attached = known;
            for (var i = 0; i < _field.Pieces.Length; i++)
            {
                if (without.Contains(i))
                {
                    continue;
                }
                if (!_field.Pieces[i].Hard)
                {
                    soft.Add(i);
                }
                if (!known.Contains(i) && HoldsHull(Solid(i)))
                {
                    attached.Add(i);
                }
            }
            attached |= Grow(attached & soft, soft);
            PartSet previous;
            do
            {
                previous = attached;
                attached = Pass(attached, soft, without);
            }
            while (attached != previous);
            return attached;
        }

        // Every group and hard piece not yet attached, in order, each seeing what the ones before it attached.
        private PartSet Pass(PartSet attached, PartSet soft, PartSet without)
        {
            var searched = attached | without;
            for (var i = 0; i < _field.Pieces.Length; i++)
            {
                if (searched.Contains(i))
                {
                    continue;
                }
                // Whatever holds one member holds them all, so once per pass is enough.
                var piece = new PartSet();
                piece.Add(i);
                var group = soft.Contains(i) ? Grow(piece, soft) : piece;
                searched |= group;
                if (Holds(group, attached, soft))
                {
                    attached |= group;
                }
            }
            return attached;
        }

        // All soft pieces that the given ones reach through each other.
        private PartSet Grow(PartSet group, PartSet soft)
        {
            var queue = new NativeList<int>(_field.Pieces.Length, Allocator.Temp);
            for (var i = group.Next(-1); i < PartSet.Capacity; i = group.Next(i))
            {
                queue.Add(i);
            }
            for (var next = 0; next < queue.Length; next++)
            {
                var member = queue[next];
                for (var k = _starts[member]; k < _starts[member + 1]; k++)
                {
                    var other = _near[k];
                    if (soft.Contains(other) && !group.Contains(other) && Meets(other, member))
                    {
                        group.Add(other);
                        queue.Add(other);
                    }
                }
            }
            return group;
        }

        // Every hold between soft and hard is a hard part on the surface of a group, whichever side was attached first.
        private bool Holds(PartSet loose, PartSet attached, PartSet soft)
        {
            var isSoft = !(loose & soft).IsEmpty;
            var hard = isSoft ? attached & ~soft : loose;
            for (var i = hard.Next(-1); i < PartSet.Capacity; i = hard.Next(i))
            {
                if (Rests(i, isSoft ? loose : attached, !isSoft))
                {
                    return true;
                }
            }
            return false;
        }

        // Only attached clay may count on the hull.
        private bool Rests(int hard, PartSet on, bool hull)
        {
            // Surfaces take longer to search, and most parts are close to the middle of another.
            return Meets(hard, on) || Touches(Solid(hard), on, false, hull) || Touches(Solid(hard), on, true, false);
        }

        // Hard pieces keep their own shape, so they count as clay that does not blend. A melted surface swells past
        // its pieces by a quarter of the blend for each of them at most; beyond that the search could not succeed.
        private bool Touches(in ShipSolid hard, PartSet pieces, bool hardClay, bool hull)
        {
            var clay = new ClayGroup { Blend = hardClay ? 0 : _field.Blend, Hull = hull };
            for (var i = pieces.Next(-1); i < PartSet.Capacity; i = pieces.Next(i))
            {
                if (_field.Pieces[i].Hard == hardClay)
                {
                    clay.Pieces.Add(_field.Pieces[i]);
                }
            }
            // The first box of the search, as in ShipSolid.Meets.
            var box = Box(hard.Piece.Rotation, hard.Piece.Size() + Contact);
            var swell = clay.Pieces.Length * clay.Blend / 4 + Slack;
            var hullBox = ClayField.HullBlock.xyz + ClayField.HullBlock.w;
            var within = hull && Apart(hard.Piece.Center, box, ClayField.HullCenter, hullBox) <= swell;
            for (var i = 0; i < clay.Pieces.Length && !within; i++)
            {
                within = Apart(hard.Piece.Center, box, clay.Pieces[i].Center, clay.Pieces[i].Extents()) <= swell;
            }
            return within && hard.Meets(clay, Contact, ref Boxes);
        }

        // Only what comes within reach of the hull, the deck or the fin, as far as boxes around them tell, is
        // searched for a hold on them.
        private bool HoldsHull(in ShipSolid part)
        {
            var (hull, deck, fin) = (ShipSolid.Hull, ShipSolid.Deck, ShipSolid.Fin);
            return Within(part, hull, Reach(part.Piece, hull.Piece)) && Meets(part, hull) ||
                Within(part, deck, Contact) && Near(part, deck, Contact) ||
                Within(part, fin, Contact) && Near(part, fin, Contact);
        }

        private static bool Within(in ShipSolid part, in ShipSolid other, float reach)
        {
            return Apart(part.Piece.Center, part.Extents(), other.Piece.Center, other.Extents()) <= reach + Slack;
        }

        private bool Meets(int index, PartSet others)
        {
            for (var k = _starts[index]; k < _starts[index + 1]; k++)
            {
                if (others.Contains(_near[k]) && Meets(index, _near[k]))
                {
                    return true;
                }
            }
            return false;
        }

        // Each pair of pieces is compared once, whichever way round it comes up.
        private bool Meets(int a, int b)
        {
            var key = math.min(a, b) * PartSet.Capacity + math.max(a, b);
            if (!_met.TryGetValue(key, out var met))
            {
                met = Meets(Solid(a), Solid(b));
                _met.Add(key, met);
            }
            return met;
        }

        private readonly ShipSolid Solid(int index)
        {
            return new ShipSolid { Piece = _field.Pieces[index] };
        }

        // Soft clay bridges a gap of half the blend distance, but only towards other soft clay. Stop a little short
        // of the thinnest thread.
        private bool Meets(in ShipSolid part, in ShipSolid other)
        {
            Pairs++;
            return Near(part, other, Reach(part.Piece, other.Piece));
        }

        private readonly float Reach(in ClayPiece part, in ClayPiece other)
        {
            return (part.Hard || other.Hard ? 0 : 0.45f * _field.Blend) + Contact;
        }

        private bool Near(in ShipSolid part, in ShipSolid other, float reach)
        {
            return part.Reaches(other, reach, ref Contacts);
        }

        // How far apart two boxes along the ship's axes are along the axis where they are farthest apart. Never more
        // than the distance between them.
        private static float Apart(float3 a, float3 aHalf, float3 b, float3 bHalf)
        {
            return math.cmax(math.abs(a - b) - aHalf - bHalf);
        }

        // Half size along the ship's axes of a box turned this way.
        private static float3 Box(quaternion rotation, float3 half)
        {
            var axes = new float3x3(rotation);
            return math.abs(axes.c0) * half.x + math.abs(axes.c1) * half.y + math.abs(axes.c2) * half.z;
        }

        [BurstCompile]
        private struct AttachJob : IJob
        {
            internal ClayField Field;
            internal NativeReference<PartSet> Attached;

            public void Execute()
            {
                Attached.Value = new ShipAttachment(Field).Attach();
            }
        }
    }
}
