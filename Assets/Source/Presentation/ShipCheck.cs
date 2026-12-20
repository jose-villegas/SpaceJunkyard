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
                var fit = new Fit { Clay = AttachClay(), Blocked = clearance.Blocked(), Work = clearance.Work };
                for (var i = 0; i < Wings.Length; i++)
                {
                    // Both arms need a hold. Wings never hold up other parts.
                    if (HoldsArm(ShipSolid.Spar(Wings[i], 1), fit.Clay) && HoldsArm(ShipSolid.Spar(Wings[i], -1), fit.Clay))
                    {
                        fit.Wings |= 1u << i;
                    }
                }
                Result.Value = fit;
            }

            private readonly uint AttachClay()
            {
                var attached = 0u;
                uint previous;
                do
                {
                    previous = attached;
                    attached = Attach(attached, false);
                    if (attached == previous)
                    {
                        // The melted clay takes longer to search, so it only sees what nothing else holds.
                        attached = Attach(attached, true);
                    }
                }
                while (attached != previous);
                return attached;
            }

            private readonly uint Attach(uint attached, bool melted)
            {
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    var part = new ShipSolid { Piece = Field.Pieces[i] };
                    if ((attached >> i & 1) == 0 && (melted ? Sinks(part, attached) : Holds(part, attached)))
                    {
                        attached |= 1u << i;
                    }
                }
                return attached;
            }

            private readonly bool HoldsArm(in ShipSolid arm, uint attached)
            {
                return Holds(arm, attached) || Sinks(arm, attached);
            }

            // Attached soft pieces swell where they melt together. A hard part can rest on that without reaching any of them.
            private readonly bool Sinks(in ShipSolid part, uint attached)
            {
                var melted = new ClayField { Blend = Field.Blend };
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if ((attached >> i & 1) != 0 && !Field.Pieces[i].Hard)
                    {
                        melted.Pieces.Add(Field.Pieces[i]);
                    }
                }
                return part.Piece.Hard && melted.Pieces.Length > 0 && part.Meets(melted, Contact);
            }

            private readonly bool Holds(in ShipSolid part, uint attached)
            {
                if (Meets(part, new ShipSolid(ClayField.HullCenter, ClayField.HullBlock)) ||
                    part.Gap(ShipSolid.Deck) <= Contact || part.Gap(ShipSolid.Fin) <= Contact)
                {
                    return true;
                }
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if ((attached >> i & 1) != 0 && Meets(part, new ShipSolid { Piece = Field.Pieces[i] }))
                    {
                        return true;
                    }
                }
                return false;
            }

            // Soft clay bridges a gap of half the blend distance, but only towards other soft clay. Stop a little short
            // of the thinnest thread.
            private readonly bool Meets(in ShipSolid part, in ShipSolid other)
            {
                var bridge = part.Piece.Hard || other.Piece.Hard ? 0 : 0.45f * Field.Blend;
                return part.Gap(other) <= bridge + Contact;
            }
        }
    }
}
