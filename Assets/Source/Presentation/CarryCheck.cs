using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SpaceJunkyard.Presentation
{
    // Looks for what a part carries: all that no longer reaches the hull once that part is taken away. What two parts hold up
    // is carried by neither. In a heap that is off the ship, the first part of the list stands for the hull and carries all
    // others. Starts as the part is picked up, so the answer is mostly there by the time it moves.
    internal struct CarryCheck : IDisposable
    {
        private NativeReference<Answer> _answer;
        private JobHandle _job;
        private int _part;

        internal CarryCheck(ShipBlueprint blueprint, int part)
        {
            _part = part;
            var piece = 0;
            for (var i = 0; i < part; i++)
            {
                piece += ShipClay.IsPiece(blueprint.Parts[i]) ? 1 : 0;
            }
            var without = new PartSet();
            without.Add(piece);
            _answer = new NativeReference<Answer>(Allocator.Persistent);
            _job = new CarryJob
            {
                Field = ShipClay.Build(blueprint), Without = without, Result = _answer
            }.Schedule();
            PartLibrary.Watch(_job);
            JobHandle.ScheduleBatchedJobs();
        }

        internal List<int> Finish(ShipBlueprint blueprint)
        {
            return Finish(blueprint, out _, out _);
        }

        // Expects the blueprint that the check started with. Waits for the answer if it has to. Attached are the pieces that
        // hold without the part. Loose is whether the part itself held on to nothing, as at launch.
        internal List<int> Finish(ShipBlueprint blueprint, out PartSet attached, out bool loose)
        {
            var carried = new List<int>();
            attached = default;
            loose = false;
            if (_answer.IsCreated)
            {
                _job.Complete();
                var answer = _answer.Value;
                attached = answer.Without;
                loose = ShipAttachment.Loose(blueprint, answer.With).Contains(_part);
                var parts = ShipAttachment.Loose(blueprint, ~answer.Carried);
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

        private struct Answer
        {
            internal PartSet With;
            internal PartSet Without;
            internal PartSet Carried;
        }

        [BurstCompile]
        private struct CarryJob : IJob
        {
            internal ClayField Field;
            internal PartSet Without;
            internal NativeReference<Answer> Result;

            public void Execute()
            {
                var attachment = new ShipAttachment(Field);
                var without = attachment.Attach(Without);
                // Whatever holds without the part holds with it too, so only the part and what it carries are left to look at.
                var with = attachment.Attach(default, without);
                var carried = with & ~without;
                if ((with & Without).IsEmpty)
                {
                    var heap = attachment.Attach(default, with | Without) & ~with;
                    var first = new PartSet();
                    first.Add(heap.Next(-1));
                    carried = first == Without ? heap : heap & ~attachment.Attach(Without, without | first);
                }
                Result.Value = new Answer { With = with, Without = without, Carried = carried };
            }
        }
    }
}
