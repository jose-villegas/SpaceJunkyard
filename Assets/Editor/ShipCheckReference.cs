using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SpaceJunkyard.Tests
{
    // The search for loose parts as it was at 643983b, when it compared every part with every other, and the wings' tasks
    // one after another. Kept only to show that looking at neighbours alone, and at the tasks side by side, gives the same
    // verdicts. The shapes, the distances, the contact tests and what one task of the wings does are today's, so it shows
    // nothing about those. Burst compiled like the real one, so both see the same arithmetic. Parts are counted in a
    // PartSet rather than bits of a uint, so it covers ships of any size.
    internal static class ShipCheckReference
    {
        internal struct Verdict
        {
            internal PartSet Loose;
            internal bool Blocked;
            internal int Work;
        }

        internal static Verdict Run(ShipBlueprint blueprint)
        {
            using var result = new NativeReference<Fit>(Allocator.TempJob);
            var job = new FitJob { Field = ShipClay.Build(blueprint), Result = result };
            foreach (var part in blueprint.Parts)
            {
                if (part.Id == ShipClay.Wings)
                {
                    job.Wings.Add(ShipClay.Mount(part));
                }
            }
            job.Run();
            var fit = result.Value;
            var loose = new PartSet();
            var clay = 0;
            var wings = 0;
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var id = blueprint.Parts[i].Id;
                var attached = id == ShipClay.Hull ||
                    (id == ShipClay.Wings ? fit.Wings.Contains(wings++) : fit.Clay.Contains(clay++));
                if (!attached)
                {
                    loose.Add(i);
                }
            }
            return new Verdict { Loose = loose, Blocked = fit.Blocked, Work = fit.Work };
        }

        private struct Fit
        {
            internal PartSet Clay;
            internal PartSet Wings;
            internal bool Blocked;
            internal int Work;
            internal int Boxes;
        }

        [BurstCompile]
        private struct FitJob : IJob
        {
            private const float Contact = 0.01f;

            internal ClayField Field;
            internal FixedList4096Bytes<ClayPiece> Wings;
            internal NativeReference<Fit> Result;

            public void Execute()
            {
                var clearance = new WingClearance { Field = Field, Wings = Wings };
                var fit = new Fit { Blocked = clearance.Blocked(), Work = clearance.Work };
                fit.Clay = AttachClay(ref fit.Boxes);
                for (var i = 0; i < Wings.Length; i++)
                {
                    if (HoldsArm(ShipSolid.Spar(Wings[i], 1), fit.Clay, ref fit.Boxes) &&
                        HoldsArm(ShipSolid.Spar(Wings[i], -1), fit.Clay, ref fit.Boxes))
                    {
                        fit.Wings.Add(i);
                    }
                }
                Result.Value = fit;
            }

            private readonly PartSet AttachClay(ref int boxes)
            {
                var soft = new PartSet();
                var attached = new PartSet();
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if (!Field.Pieces[i].Hard)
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
                    var searched = attached;
                    for (var i = 0; i < Field.Pieces.Length; i++)
                    {
                        if (!searched.Contains(i))
                        {
                            var piece = new PartSet();
                            piece.Add(i);
                            var group = soft.Contains(i) ? Grow(piece, soft) : piece;
                            searched |= group;
                            if (Holds(group, attached, soft, ref boxes))
                            {
                                attached |= group;
                            }
                        }
                    }
                }
                while (attached != previous);
                return attached;
            }

            private readonly PartSet Grow(PartSet group, PartSet soft)
            {
                PartSet previous;
                do
                {
                    previous = group;
                    for (var i = 0; i < Field.Pieces.Length; i++)
                    {
                        if (soft.Contains(i) && !group.Contains(i) && Meets(Solid(i), group))
                        {
                            group.Add(i);
                        }
                    }
                }
                while (group != previous);
                return group;
            }

            private readonly bool Holds(PartSet loose, PartSet attached, PartSet soft, ref int boxes)
            {
                var isSoft = !(loose & soft).IsEmpty;
                var hard = isSoft ? attached & ~soft : loose;
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if (hard.Contains(i) && Rests(Solid(i), isSoft ? loose : attached, !isSoft, ref boxes))
                    {
                        return true;
                    }
                }
                return false;
            }

            private readonly bool HoldsArm(in ShipSolid arm, PartSet attached, ref int boxes)
            {
                return HoldsHull(arm) || Rests(arm, attached, true, ref boxes);
            }

            private readonly bool Rests(in ShipSolid hard, PartSet on, bool hull, ref int boxes)
            {
                return Meets(hard, on) || hard.Meets(Surface(on, false, hull), Contact, ref boxes) ||
                    hard.Meets(Surface(on, true, false), Contact, ref boxes);
            }

            private readonly ClayGroup Surface(PartSet pieces, bool hard, bool hull)
            {
                var clay = new ClayGroup { Blend = hard ? 0 : Field.Blend, Hull = hull };
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if (pieces.Contains(i) && Field.Pieces[i].Hard == hard)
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

            private readonly bool Meets(in ShipSolid part, PartSet others)
            {
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if (others.Contains(i) && Meets(part, Solid(i)))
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

            private readonly bool Meets(in ShipSolid part, in ShipSolid other)
            {
                var bridge = part.Piece.Hard || other.Piece.Hard ? 0 : 0.45f * Field.Blend;
                return Near(part, other, bridge + Contact);
            }

            private static bool Near(in ShipSolid part, in ShipSolid other, float reach)
            {
                var work = new ContactWork();
                return part.Reaches(other, reach, ref work);
            }
        }
    }
}
