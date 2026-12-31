using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // Looks for what a part carries: all that no longer reaches the hull once that part is taken away. What two parts hold up
    // is carried by neither. In a heap that is off the ship, the first part of the list stands for the hull and carries all
    // others. Starts as the part is picked up, so the answer is mostly there by the time it moves.
    internal struct CarryCheck : IDisposable
    {
        private NativeReference<Answer> _answer;
        private JobHandle _job;
        private int _part;

        // Together are all parts that are taken away with this one, itself among them.
        internal CarryCheck(ShipBlueprint blueprint, int part, IReadOnlyList<int> together = null)
        {
            _part = part;
            var (without, all, piece) = (new PartSet(), new PartSet(), 0);
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                if (!ShipClay.IsPiece(blueprint.Parts[i]))
                {
                    continue;
                }
                if (i == part)
                {
                    without.Add(piece);
                }
                if (i == part || together != null && together.Contains(i))
                {
                    all.Add(piece);
                }
                piece++;
            }
            _answer = new NativeReference<Answer>(Allocator.Persistent);
            _job = new CarryJob
            {
                Field = ShipClay.Build(blueprint), Without = without, Together = all, Result = _answer
            }.Schedule();
            PartLibrary.Watch(_job);
            JobHandle.ScheduleBatchedJobs();
        }

        // What goes with this part if only that is removed. Its copies stay, and so does what hangs on them.
        internal static List<int> On(ShipBlueprint blueprint, int part)
        {
            var gone = new CarryCheck(blueprint, part).Finish(blueprint);
            foreach (var copy in blueprint.Copies(part))
            {
                if (copy != part && gone.Remove(copy))
                {
                    var kept = new CarryCheck(blueprint, copy).Finish(blueprint);
                    gone.RemoveAll(kept.Contains);
                }
            }
            return gone;
        }

        internal List<int> Finish(ShipBlueprint blueprint)
        {
            return Finish(blueprint, out _, out _);
        }

        // Expects the blueprint that the check started with. Waits for the answer if it has to. Attached are the pieces that
        // hold without all that is taken away. Loose is whether the part itself held on to nothing, as at launch.
        internal List<int> Finish(ShipBlueprint blueprint, out PartSet attached, out bool loose)
        {
            var carried = new List<int>();
            attached = default;
            loose = false;
            if (_answer.IsCreated)
            {
                _job.Complete();
                var answer = _answer.Value;
                attached = answer.Rest;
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
            internal PartSet Rest;
            internal PartSet Carried;
        }

        [BurstCompile]
        private struct CarryJob : IJob
        {
            internal ClayField Field;
            internal PartSet Without;
            internal PartSet Together;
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
                var rest = Together == Without ? without : attachment.Attach(Together);
                Result.Value = new Answer { With = with, Rest = rest, Carried = carried };
            }
        }
    }
}
