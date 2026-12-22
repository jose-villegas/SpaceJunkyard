using System;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Looks for loose parts and blocked wings on a worker thread. Wings that nearly touch can take many frames.
    internal struct ShipCheck : IDisposable
    {
        private NativeReference<Fit> _fit;
        private JobHandle _job;

        internal bool Running => _fit.IsCreated;
        internal bool Done => Running && _job.IsCompleted;

        internal ShipCheck(ShipBlueprint blueprint)
        {
            _fit = new NativeReference<Fit>(Allocator.Persistent);
            var job = new FitJob { Field = ShipClay.Build(blueprint), Result = _fit };
            foreach (var part in blueprint.Parts)
            {
                if (part.Id == ShipClay.Wings)
                {
                    job.Wings.Add(ShipClay.Mount(part));
                }
            }
            _job = job.Schedule();
            JobHandle.ScheduleBatchedJobs();
        }

        // Forgets the result without waiting for it.
        public void Dispose()
        {
            if (Running)
            {
                _fit.Dispose(_job);
            }
            this = default;
        }

        // Expects the blueprint that the check started with.
        internal void Finish(ShipBlueprint blueprint, ref ShipInspection inspection)
        {
            _job.Complete();
            var fit = _fit.Value;
            Dispose();
            inspection.Loose = FindLoose(blueprint, fit);
            inspection.WingsBlocked = fit.Blocked;
            inspection.Work = fit.Work;
            inspection.Boxes = fit.Boxes;
            inspection.Pairs = fit.Pairs;
            inspection.Settled = fit.Settled;
            inspection.SettledBoxes = fit.SettledBoxes;
            inspection.Checking = false;
        }

        private static PartSet FindLoose(ShipBlueprint blueprint, in Fit fit)
        {
            var loose = new PartSet();
            var clay = 0;
            var wings = 0;
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var id = blueprint.Parts[i].Id;
                var attached = id == ShipClay.Hull || (id == ShipClay.Wings ? fit.Wings.Contains(wings++) : fit.Clay.Contains(clay++));
                if (!attached)
                {
                    loose.Add(i);
                }
            }
            return loose;
        }

        // Attached clay modules and wings, in the order they were added to the job.
        private struct Fit
        {
            internal PartSet Clay;
            internal PartSet Wings;
            internal bool Blocked;
            internal int Work;
            internal int Boxes;
            internal int Pairs;
            internal int Settled;
            internal int SettledBoxes;
        }

        [BurstCompile]
        private struct FitJob : IJob
        {
            internal ClayField Field;
            internal FixedList512Bytes<ClayPiece> Wings;
            internal NativeReference<Fit> Result;

            public void Execute()
            {
                var clearance = new WingClearance { Field = Field, Wings = Wings };
                var fit = new Fit { Blocked = clearance.Blocked(), Work = clearance.Work };
                var attachment = new Attachment(Field);
                fit.Clay = attachment.AttachClay();
                for (var i = 0; i < Wings.Length; i++)
                {
                    // Both arms need a hold. Wings never hold up other parts.
                    if (attachment.HoldsArm(ShipSolid.Spar(Wings[i], 1), fit.Clay) &&
                        attachment.HoldsArm(ShipSolid.Spar(Wings[i], -1), fit.Clay))
                    {
                        fit.Wings.Add(i);
                    }
                }
                fit.Boxes = attachment.Boxes;
                fit.Pairs = attachment.Pairs;
                fit.Settled = attachment.Settled;
                fit.SettledBoxes = attachment.SettledBoxes;
                Result.Value = fit;
            }
        }

        // Which pieces hold on to the hull, directly or through each other. A piece is only ever compared with the pieces
        // whose bounds come within reach of its own, and each pair only once.
        private struct Attachment
        {
            private const float Contact = 0.01f;
            // Room on top of box bounds that never exceed the real gap, so pruning with them never drops a pair that
            // could touch. It does not cover the quick search in ShipSolid, which has reported gaps up to 0.077 too
            // long and has no bound: ShipSolid.Reaches settles every pair that the search leaves open.
            private const float Slack = 0.05f;

            internal int Boxes;
            internal int Pairs;
            // Pairs that the search left open, and the boxes spent settling them.
            internal int Settled;
            internal int SettledBoxes;
            private ClayField _field;
            // The pieces near each piece, one run after another, from the lowest place up.
            private NativeList<int> _starts;
            private NativeList<int> _near;
            private NativeHashMap<int, bool> _met;

            internal Attachment(in ClayField field)
            {
                Boxes = 0;
                Pairs = 0;
                Settled = 0;
                SettledBoxes = 0;
                _field = field;
                var count = field.Pieces.Length;
                _starts = new NativeList<int>(count + 1, Allocator.Temp);
                _near = new NativeList<int>(8 * count, Allocator.Temp);
                _met = new NativeHashMap<int, bool>(8 * count, Allocator.Temp);
                for (var i = 0; i < count; i++)
                {
                    _starts.Add(_near.Length);
                    for (var j = 0; j < count; j++)
                    {
                        var a = field.Pieces[i];
                        var b = field.Pieces[j];
                        if (j != i && Apart(a.Center, a.Extents(), b.Center, b.Extents()) <= Reach(a, b) + Slack)
                        {
                            _near.Add(j);
                        }
                    }
                }
                _starts.Add(_near.Length);
            }

            // Soft pieces that hold each other form a group with one surface. A hard piece stands alone. Starting from the
            // hull, groups and hard pieces then hold each other in any order.
            internal PartSet AttachClay()
            {
                var soft = new PartSet();
                var attached = new PartSet();
                for (var i = 0; i < _field.Pieces.Length; i++)
                {
                    if (!_field.Pieces[i].Hard)
                    {
                        soft.Add(i);
                    }
                    if (HoldsHull(Solid(i)))
                    {
                        attached.Add(i);
                    }
                }
                attached |= Grow(attached & soft, soft);
                PartSet previous;
                do
                {
                    previous = attached;
                    attached = Pass(attached, soft);
                }
                while (attached != previous);
                return attached;
            }

            // Every group and hard piece not yet attached, in order, each seeing what the ones before it attached.
            private PartSet Pass(PartSet attached, PartSet soft)
            {
                var searched = attached;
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

            internal bool HoldsArm(in ShipSolid arm, PartSet attached)
            {
                return HoldsHull(arm) || Rests(arm, -1, attached, true);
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
                    if (Rests(Solid(i), i, isSoft ? loose : attached, !isSoft))
                    {
                        return true;
                    }
                }
                return false;
            }

            // Only attached clay may count on the hull. The index is the hard piece's place, or -1 for a wing's arm.
            private bool Rests(in ShipSolid hard, int index, PartSet on, bool hull)
            {
                // Surfaces take longer to search, and most parts are close to the middle of another.
                return Meets(hard, index, on) || Touches(hard, on, false, hull) || Touches(hard, on, true, false);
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
                var box = Box(hard.Piece.Rotation, (hard.Block.w == 0 ? hard.Piece.Size() : hard.Block.xyz + hard.Block.w) + Contact);
                var swell = clay.Pieces.Length * clay.Blend / 4 + Slack;
                var hullBox = ClayField.HullBlock.xyz + ClayField.HullBlock.w;
                var within = hull && Apart(hard.Piece.Center, box, ClayField.HullCenter, hullBox) <= swell;
                for (var i = 0; i < clay.Pieces.Length && !within; i++)
                {
                    within = Apart(hard.Piece.Center, box, clay.Pieces[i].Center, clay.Pieces[i].Extents()) <= swell;
                }
                return within && hard.Meets(clay, Contact, ref Boxes);
            }

            private bool HoldsHull(in ShipSolid part)
            {
                return Meets(part, ShipSolid.Hull) || Near(part, ShipSolid.Deck, Contact) || Near(part, ShipSolid.Fin, Contact);
            }

            // A piece by its place, or a wing's arm, against the others within reach.
            private bool Meets(in ShipSolid part, int index, PartSet others)
            {
                if (index >= 0)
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
                var extents = Box(part.Piece.Rotation, part.Block.xyz + part.Block.w);
                for (var i = others.Next(-1); i < PartSet.Capacity; i = others.Next(i))
                {
                    var other = _field.Pieces[i];
                    if (Apart(part.Piece.Center, extents, other.Center, other.Extents()) <= Contact + Slack &&
                        Meets(part, Solid(i)))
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
                return part.Reaches(other, reach, ref Settled, ref SettledBoxes);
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
        }
    }
}
