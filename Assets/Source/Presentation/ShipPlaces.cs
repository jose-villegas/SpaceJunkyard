using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // The parts of a design that stand where they may not, by the rules of the hand but all at once. As places in its list of
    // parts.
    internal struct ShipPlaces
    {
        // They do not reach the hull, not even through each other.
        internal PartSet Apart;
        internal PartSet TooDeep;
        // Engines whose flame goes into the clay.
        internal PartSet Burning;
        // All of these, and whatever holds on only through them.
        internal PartSet Off;

        internal readonly bool Valid => Off.IsEmpty;

        // Of two parts that are too deep in each other it is the suspect that does not belong there, or else the later one.
        internal static ShipPlaces Of(ShipBlueprint ship, in PartSet suspects = default)
        {
            var field = ShipClay.Build(ship);
            using var stands = new NativeArray<PartStand>(field.Pieces.Length, Allocator.TempJob);
            using var result = new NativeReference<ShipPlaces>(Allocator.TempJob);
            var job = new PlacesJob { Field = field, Stands = stands, Result = result };
            var (parts, piece) = (new PartSet(), 0);
            for (var i = 0; i < ship.Parts.Count; i++)
            {
                if (!ShipClay.IsPiece(ship.Parts[i]))
                {
                    continue;
                }
                parts.Add(i);
                if (suspects.Contains(i))
                {
                    job.Suspects.Add(piece);
                }
                PartLibrary.TryFindStand(ship.Parts[i].Id, out var stand);
                job.Stands[piece++] = stand;
            }
            job.Run();
            var places = result.Value;
            return new ShipPlaces
            {
                Apart = parts.Pick(places.Apart), TooDeep = parts.Pick(places.TooDeep), Burning = parts.Pick(places.Burning),
                Off = parts.Pick(places.Off)
            };
        }

        [BurstCompile]
        private struct PlacesJob : IJob
        {
            internal ClayField Field;
            internal PartSet Suspects;
            internal NativeArray<PartStand> Stands;
            // By piece and not yet by part.
            internal NativeReference<ShipPlaces> Result;

            public void Execute()
            {
                var all = new PartSet();
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    all.Add(i);
                }
                var places = new ShipPlaces { TooDeep = new SeatSearch(Field, default).Meet(Suspects, out var holds) };
                places.Apart = all & ~SeatSearch.Hold(holds, Field.Pieces.Length, default) & ~places.TooDeep;
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if (Stands[i].Engine && !(places.Apart | places.TooDeep).Contains(i) && Burns(i))
                    {
                        places.Burning.Add(i);
                    }
                }
                var wrong = places.Apart | places.TooDeep | places.Burning;
                places.Off = all & ~SeatSearch.Hold(holds, Field.Pieces.Length, wrong);
                Result.Value = places;
            }

            private bool Burns(int engine)
            {
                var itself = new PartSet();
                itself.Add(engine);
                var piece = Field.Pieces[engine];
                return new Footing { Clay = Field.Subset(~itself, false) }.Burns(new Pose(piece.Center, piece.Rotation), Stands[engine]);
            }
        }
    }
}
