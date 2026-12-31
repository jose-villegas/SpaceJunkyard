using System;
using System.Reflection;
using System.Threading;
using SpaceJunkyard.Presentation.Clay;
using Unity.Jobs;

namespace SpaceJunkyard.Tests.Clay
{
    // Keeps the lighter mesh that a surface is making unfinished until disposed, however quick the workers are. Whoever
    // waits for it on the main thread waits until the gate gives up, and then it is no longer held.
    internal sealed class HeldReduction : IDisposable
    {
        private static readonly ManualResetEventSlim Gate = new(true);
        private readonly JobHandle _job;

        internal bool Held => !Gate.IsSet && !_job.IsCompleted;

        internal HeldReduction(ClaySurface surface)
        {
            Gate.Reset();
            var reduce = typeof(ClaySurface).GetField("_reduce", BindingFlags.Instance | BindingFlags.NonPublic);
            _job = new WaitJob().Schedule((JobHandle)reduce.GetValue(surface));
            reduce.SetValue(surface, _job);
            JobHandle.ScheduleBatchedJobs();
        }

        public void Dispose()
        {
            Gate.Set();
            _job.Complete();
        }

        // Not compiled by Burst, so it may wait for the test.
        private struct WaitJob : IJob
        {
            public void Execute()
            {
                Gate.Wait(20000);
            }
        }
    }
}