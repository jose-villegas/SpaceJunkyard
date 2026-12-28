using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SpaceJunkyard.Presentation
{
    // Looks for what a part carries: all that no longer reaches the hull once that part is taken away. What two parts hold up
    // is carried by neither, and what was loose before by none. Starts as the part is picked up, so the answer is mostly
    // there by the time it moves.
    internal struct CarryCheck : IDisposable
    {
        private NativeReference<Answer> _answer;
        private JobHandle _job;
        private int _part;

        internal CarryCheck(ShipBlueprint blueprint, int part)
        {
            _part = part;
            _answer = default;
            _job = default;
            if (!IsClay(blueprint.Parts[part]))
            {
                // Wings hold nothing.
                return;
            }
            var piece = 0;
            for (var i = 0; i < part; i++)
            {
                piece += IsClay(blueprint.Parts[i]) ? 1 : 0;
            }
            var without = new PartSet();
            without.Add(piece);
            _answer = new NativeReference<Answer>(Allocator.Persistent);
            _job = new CarryJob
            {
                Field = ShipClay.Build(blueprint), Wings = AttachedParts.WingsOf(blueprint), Without = without, Result = _answer
            }.Schedule();
            PartLibrary.Watch(_job);
            JobHandle.ScheduleBatchedJobs();
        }

        // Expects the blueprint that the check started with. Waits for the answer if it has to.
        internal List<int> Finish(ShipBlueprint blueprint)
        {
            var carried = new List<int>();
            if (_answer.IsCreated)
            {
                _job.Complete();
                var answer = _answer.Value;
                var parts = answer.Without.Loose(blueprint) & ~answer.With.Loose(blueprint);
                for (var i = parts.Next(-1); i < PartSet.Capacity; i = parts.Next(i))
                {
                    if (i != _part)
                    {
                        carried.Add(i);
                    }
                }
            }
            Dispose();
            return carried;
        }

        // Forgets the answer without waiting for it.
        public void Dispose()
        {
            if (_answer.IsCreated)
            {
                _answer.Dispose(_job);
            }
            this = default;
        }

        private static bool IsClay(ShipPart part)
        {
            return part.Id != ShipClay.Hull && part.Id != ShipClay.Wings;
        }

        private struct Answer
        {
            internal AttachedParts With;
            internal AttachedParts Without;
        }

        [BurstCompile]
        private struct CarryJob : IJob
        {
            internal ClayField Field;
            internal FixedList4096Bytes<ClayPiece> Wings;
            internal PartSet Without;
            internal NativeReference<Answer> Result;

            public void Execute()
            {
                var attachment = new ShipAttachment(Field);
                Result.Value = new Answer { With = attachment.Attach(Wings), Without = attachment.Attach(Wings, Without) };
            }
        }
    }
}
