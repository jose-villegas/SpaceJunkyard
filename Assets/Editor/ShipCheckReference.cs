using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SpaceJunkyard.Tests
{
    // The ship check exactly as it was at 643983b, when it compared every part with every other. Kept only to show that
    // the check that looks at neighbours gives the same verdicts. Burst compiled like the real one, so both see the same
    // arithmetic.
    internal static class ShipCheckReference
    {
        internal struct Verdict
        {
            internal uint Loose;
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
            return new Verdict { Loose = loose, Blocked = fit.Blocked, Work = fit.Work };
        }

        private struct Fit
        {
            internal uint Clay;
            internal uint Wings;
            internal bool Blocked;
            internal int Work;
            internal int Boxes;
        }

        [BurstCompile]
        private struct FitJob : IJob
        {
            private const float Contact = 0.01f;

            internal ClayField Field;
            internal FixedList512Bytes<ClayPiece> Wings;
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
                        fit.Wings |= 1u << i;
                    }
                }
                Result.Value = fit;
            }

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
                            var group = (soft & piece) == 0 ? piece : Grow(piece, soft);
                            searched |= group;
                            attached |= Holds(group, attached, soft, ref boxes) ? group : 0;
                        }
                    }
                }
                while (attached != previous);
                return attached;
            }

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

            private readonly bool Rests(in ShipSolid hard, uint on, bool hull, ref int boxes)
            {
                return Meets(hard, on) || hard.Meets(Surface(on, false, hull), Contact, ref boxes) ||
                    hard.Meets(Surface(on, true, false), Contact, ref boxes);
            }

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

            private readonly bool Meets(in ShipSolid part, in ShipSolid other)
            {
                var bridge = part.Piece.Hard || other.Piece.Hard ? 0 : 0.45f * Field.Blend;
                return Near(part, other, bridge + Contact);
            }

            private static bool Near(in ShipSolid part, in ShipSolid other, float reach)
            {
                var (settled, boxes) = (0, 0);
                return part.Reaches(other, reach, ref settled, ref boxes);
            }
        }
    }
}
