using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Everything that keeps a design on the ground.
    internal struct ShipInspection
    {
        internal ShipNeeds Missing;
        internal int Over;
        // One bit for each entry in the blueprint's parts list.
        internal uint Loose;
        internal bool WingsBlocked;
        internal bool Stranded;

        internal readonly bool Ready =>
            Missing == ShipNeeds.None && Over <= 0 && Loose == 0 && !WingsBlocked && !Stranded;

        // Expects a blueprint that passed TryDerive with these specs.
        internal static ShipInspection Of(ShipBlueprint blueprint, in ShipSpecs specs, int funds)
        {
            var job = new FitJob
            {
                Field = ShipClay.Build(blueprint), Result = new NativeReference<Fit>(Allocator.TempJob)
            };
            foreach (var part in blueprint.Parts)
            {
                if (part.Id == ShipClay.Wings)
                {
                    job.Wings.Add(ShipClay.Mount(part));
                }
            }
            job.Run();
            var fit = job.Result.Value;
            job.Result.Dispose();
            return new ShipInspection
            {
                Missing = specs.Missing,
                Over = specs.Price - funds,
                Loose = FindLoose(blueprint, fit),
                WingsBlocked = fit.Blocked,
                Stranded = specs.Flightworthy && !FirstTrip.CanFinish(specs)
            };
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
                var fit = new Fit
                {
                    Clay = AttachClay(), Blocked = new WingClearance { Field = Field, Wings = Wings }.Blocked()
                };
                for (var i = 0; i < Wings.Length; i++)
                {
                    // Both arms need a hold. Wings never hold up other parts.
                    if (Holds(ShipSolid.Spar(Wings[i], 1), fit.Clay, 0) && Holds(ShipSolid.Spar(Wings[i], -1), fit.Clay, 0))
                    {
                        fit.Wings |= 1u << i;
                    }
                }
                Result.Value = fit;
            }

            private readonly uint AttachClay()
            {
                // Soft clay bridges a gap of half the blend distance. Stop a little short of the thinnest thread.
                var bridge = 0.45f * Field.Blend;
                var attached = 0u;
                uint previous;
                do
                {
                    previous = attached;
                    for (var i = 0; i < Field.Pieces.Length; i++)
                    {
                        if ((attached >> i & 1) == 0 &&
                            Holds(new ShipSolid { Piece = Field.Pieces[i] }, attached, bridge))
                        {
                            attached |= 1u << i;
                        }
                    }
                }
                while (attached != previous);
                return attached;
            }

            private readonly bool Holds(in ShipSolid part, uint attached, float bridge)
            {
                if (part.Gap(new ShipSolid(ClayField.HullCenter, ClayField.HullBlock)) <= bridge + Contact ||
                    part.Gap(ShipSolid.Deck) <= Contact || part.Gap(ShipSolid.Fin) <= Contact)
                {
                    return true;
                }
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if ((attached >> i & 1) != 0 &&
                        part.Gap(new ShipSolid { Piece = Field.Pieces[i] }) <= bridge + Contact)
                    {
                        return true;
                    }
                }
                return false;
            }
        }
    }
}
