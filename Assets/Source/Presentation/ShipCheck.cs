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
        private NativeArray<int> _pairs;

        internal bool Running => _fit.IsCreated;
        internal bool Done => Running && _job.IsCompleted;

        internal ShipCheck(ShipBlueprint blueprint)
        {
            _fit = new NativeReference<Fit>(Allocator.Persistent);
            _pairs = new NativeArray<int>(1, Allocator.Persistent);
            var job = new FitJob { Field = ShipClay.Build(blueprint), Result = _fit, Pairs = _pairs };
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
                _pairs.Dispose(_job);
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
            inspection.Checking = false;
        }

        private static uint FindLoose(ShipBlueprint blueprint, in Fit fit)
        {
            var loose = 0u;
            var clay = 0;
            var wings = 0;
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var id = blueprint.Parts[i].Id;
                var attached = id == ShipClay.Hull ||
                    (id == ShipClay.Wings ? fit.Wings >> wings++ & 1 : fit.Clay >> clay++ & 1) != 0;
                loose |= attached ? 0 : 1u << i;
            }
            return loose;
        }

        // Attached clay modules and wings, in the order they were added to the job.
        private struct Fit
        {
            internal uint Clay;
            internal uint Wings;
            internal bool Blocked;
            internal int Work;
            internal int Boxes;
            internal int Pairs;
        }

        [BurstCompile]
        private struct FitJob : IJob
        {
            private const float Contact = 0.01f;

            internal ClayField Field;
            internal FixedList512Bytes<ClayPiece> Wings;
            internal NativeReference<Fit> Result;
            internal NativeArray<int> Pairs;

            public void Execute()
            {
                var clearance = new WingClearance { Field = Field, Wings = Wings };
                var fit = new Fit { Blocked = clearance.Blocked(), Work = clearance.Work };
                fit.Clay = AttachClay(ref fit.Boxes);
                for (var i = 0; i < Wings.Length; i++)
                {
                    // Both arms need a hold. Wings never hold up other parts.
                    if (HoldsArm(ShipSolid.Spar(Wings[i], 1), fit.Clay, ref fit.Boxes) &&
                        HoldsArm(ShipSolid.Spar(Wings[i], -1), fit.Clay, ref fit.Boxes))
                    {
                        fit.Wings |= 1u << i;
                    }
                }
                fit.Pairs = Pairs[0];
                Result.Value = fit;
            }

            // Soft pieces that hold each other form a group with one surface. A hard piece stands alone. Starting from the
            // hull, groups and hard pieces then hold each other in any order.
            private readonly uint AttachClay(ref int boxes)
            {
                var soft = 0u;
                var attached = 0u;
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    soft |= Field.Pieces[i].Hard ? 0 : 1u << i;
                    attached |= HoldsHull(Solid(i)) ? 1u << i : 0;
                }
                attached |= Grow(attached & soft, soft);
                uint previous;
                do
                {
                    previous = attached;
                    var searched = attached;
                    for (var i = 0; i < Field.Pieces.Length; i++)
                    {
                        var piece = 1u << i;
                        if ((searched & piece) == 0)
                        {
                            // Whatever holds one member holds them all, so once per pass is enough.
                            var group = (soft & piece) == 0 ? piece : Grow(piece, soft);
                            searched |= group;
                            attached |= Holds(group, attached, soft, ref boxes) ? group : 0;
                        }
                    }
                }
                while (attached != previous);
                return attached;
            }

            // All soft pieces that the given ones reach through each other.
            private readonly uint Grow(uint group, uint soft)
            {
                uint previous;
                do
                {
                    previous = group;
                    for (var i = 0; i < Field.Pieces.Length; i++)
                    {
                        group |= (soft & ~group & 1u << i) != 0 && Meets(Solid(i), group) ? 1u << i : 0;
                    }
                }
                while (group != previous);
                return group;
            }

            // Every hold between soft and hard is a hard part on the surface of a group, whichever side was attached first.
            private readonly bool Holds(uint loose, uint attached, uint soft, ref int boxes)
            {
                var isSoft = (loose & soft) != 0;
                var hard = isSoft ? attached & ~soft : loose;
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if ((hard >> i & 1) != 0 && Rests(Solid(i), isSoft ? loose : attached, !isSoft, ref boxes))
                    {
                        return true;
                    }
                }
                return false;
            }

            private readonly bool HoldsArm(in ShipSolid arm, uint attached, ref int boxes)
            {
                return HoldsHull(arm) || Rests(arm, attached, true, ref boxes);
            }

            // Only attached clay may count on the hull.
            private readonly bool Rests(in ShipSolid hard, uint on, bool hull, ref int boxes)
            {
                // Surfaces take longer to search, and most parts are close to the middle of another.
                return Meets(hard, on) || hard.Meets(Surface(on, false, hull), Contact, ref boxes) ||
                    hard.Meets(Surface(on, true, false), Contact, ref boxes);
            }

            // Hard pieces keep their own shape, so they count as clay that does not blend.
            private readonly ClayGroup Surface(uint pieces, bool hard, bool hull)
            {
                var clay = new ClayGroup { Blend = hard ? 0 : Field.Blend, Hull = hull };
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if ((pieces >> i & 1) != 0 && Field.Pieces[i].Hard == hard)
                    {
                        clay.Pieces.Add(Field.Pieces[i]);
                    }
                }
                return clay;
            }

            private readonly bool HoldsHull(in ShipSolid part)
            {
                return Meets(part, ShipSolid.Hull) || Near(part, ShipSolid.Deck, Contact) || Near(part, ShipSolid.Fin, Contact);
            }

            private readonly bool Meets(in ShipSolid part, uint others)
            {
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if ((others >> i & 1) != 0 && Meets(part, Solid(i)))
                    {
                        return true;
                    }
                }
                return false;
            }

            private readonly ShipSolid Solid(int index)
            {
                return new ShipSolid { Piece = Field.Pieces[index] };
            }

            // Soft clay bridges a gap of half the blend distance, but only towards other soft clay. Stop a little short
            // of the thinnest thread.
            private readonly bool Meets(in ShipSolid part, in ShipSolid other)
            {
                var pairs = Pairs;
                pairs[0]++;
                var bridge = part.Piece.Hard || other.Piece.Hard ? 0 : 0.45f * Field.Blend;
                return Near(part, other, bridge + Contact);
            }

            // The collar of a booster can hide the shortest gap from one side.
            private static bool Near(in ShipSolid part, in ShipSolid other, float reach)
            {
                return part.Gap(other) <= reach || other.Gap(part) <= reach;
            }
        }
    }
}
