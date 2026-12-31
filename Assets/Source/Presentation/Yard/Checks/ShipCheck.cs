using System;
using System.Threading;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // Looks for loose parts, blocked wings and the balance on the workers: the clay on one, the balance on one, the wings'
    // tasks on any. Wings that nearly touch take the longest.
    internal struct ShipCheck : IDisposable
    {
        private NativeReference<Fit> _fit;
        // Whether each of the wings' tasks found them blocked, and the work it took.
        private NativeArray<int2> _wings;
        // A task that found them blocked, the first as far as the others know.
        private NativeArray<int> _blocked;
        private ShipBalanceJob _balance;
        private JobHandle _balanceWork;
        private JobHandle _job;
        private bool _stopped;

        internal bool Running => _fit.IsCreated;
        internal bool Done => Running && _job.IsCompleted;
        internal bool BalanceDone => !Running || _balanceWork.IsCompleted;

        internal ShipCheck(ShipBlueprint blueprint, ShipCatalog catalog, JobHandle previousBalance = default)
        {
            _fit = new NativeReference<Fit>(Allocator.Persistent);
            var field = ShipClay.Build(blueprint);
            var clearance = new WingClearance { Field = field, Wings = ShipClay.Masts(blueprint) };
            _wings = new NativeArray<int2>(clearance.Tasks, Allocator.Persistent);
            _blocked = new NativeArray<int>(1, Allocator.Persistent) { [0] = int.MaxValue };
            var tasks = new ClearanceJob { Clearance = clearance, Results = _wings, Blocked = _blocked }.Schedule(_wings.Length, 1);
            var clay = new FitJob { Field = field, Result = _fit }.Schedule();
            _balance = new ShipBalanceJob(blueprint, catalog);
            var verdict = new VerdictJob { Wings = _wings, Result = _fit }.Schedule(JobHandle.CombineDependencies(tasks, clay));
            _balanceWork = _balance.Schedule(previousBalance);
            _job = JobHandle.CombineDependencies(verdict, _balanceWork);
            PartLibrary.Watch(_job);
            _stopped = false;
            JobHandle.ScheduleBatchedJobs();
        }

        // Nobody wants the result any more. What is under way ends as early as it can.
        internal void Stop()
        {
            if (Running)
            {
                _stopped = true;
                _balance.Stop();
            }
        }

        // Forgets the result without waiting for it.
        public void Dispose()
        {
            if (Running)
            {
                Stop();
                _fit.Dispose(_job);
                _wings.Dispose(_job);
                _blocked.Dispose(_job);
                _balance.Dispose(_job);
            }
            this = default;
        }

        // Expects the blueprint that the check started with.
        internal void Finish(ShipBlueprint blueprint, ref ShipInspection inspection)
        {
            if (_stopped)
            {
                throw new InvalidOperationException("A check that was stopped has no result.");
            }
            _job.Complete();
            var fit = _fit.Value;
            inspection.Balance = _balance.Result;
            inspection.Drive = _balance.Drive();
            inspection.Throttles = _balance.ThrottlesByPart();
            Dispose();
            inspection.Loose = ShipAttachment.Loose(blueprint, fit.Attached);
            inspection.WingsBlocked = fit.Blocked;
            inspection.Work = fit.Work;
            inspection.Boxes = fit.Boxes;
            inspection.Pairs = fit.Pairs;
            inspection.Contacts = fit.Contacts;
            inspection.Checking = false;
        }

        private struct Fit
        {
            internal PartSet Attached;
            internal bool Blocked;
            internal int Work;
            internal int Boxes;
            internal int Pairs;
            internal ContactWork Contacts;
        }

        // One of the wings' tasks, on its own. The verdict only takes the tasks up to the first that finds the wings blocked,
        // so those after one that did are left out. Two may write at once: either is right, and the later only leaves out less.
        [BurstCompile]
        private struct ClearanceJob : IJobParallelFor
        {
            internal WingClearance Clearance;
            [WriteOnly] internal NativeArray<int2> Results;
            [NativeDisableParallelForRestriction] internal NativeArray<int> Blocked;

            public void Execute(int index)
            {
                ref var first = ref Blocked.AsSpan()[0];
                if (index > Volatile.Read(ref first))
                {
                    Results[index] = default;
                    return;
                }
                var clearance = Clearance;
                var blocked = clearance.Blocks(index);
                if (blocked && index < Volatile.Read(ref first))
                {
                    Volatile.Write(ref first, index);
                }
                Results[index] = new int2(blocked ? 1 : 0, clearance.Work);
            }
        }

        // The tasks in order up to the first that finds the wings blocked, so the work is what one thread doing them in
        // turn would have counted.
        [BurstCompile]
        private struct VerdictJob : IJob
        {
            [ReadOnly] internal NativeArray<int2> Wings;
            internal NativeReference<Fit> Result;

            public void Execute()
            {
                var fit = Result.Value;
                for (var i = 0; i < Wings.Length && !fit.Blocked; i++)
                {
                    fit.Blocked = Wings[i].x != 0;
                    fit.Work += Wings[i].y;
                }
                Result.Value = fit;
            }
        }

        [BurstCompile]
        private struct FitJob : IJob
        {
            internal ClayField Field;
            internal NativeReference<Fit> Result;

            public void Execute()
            {
                var fit = new Fit();
                var attachment = new ShipAttachment(Field);
                fit.Attached = attachment.Attach();
                fit.Boxes = attachment.Boxes;
                fit.Pairs = attachment.Pairs;
                fit.Contacts = attachment.Contacts;
                Result.Value = fit;
            }
        }
    }
}
