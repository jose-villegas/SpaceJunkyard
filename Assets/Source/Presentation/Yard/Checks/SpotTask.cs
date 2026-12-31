using System;
using System.Threading;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // Looks for the place of a tapped part on the workers, while the game goes on. It ends at the very place that SpotSearch finds
    // on its own.
    internal struct SpotTask : IDisposable
    {
        // All looks that SpotSearch may take: quick, close, and close without balance.
        private const int Looks = 3;

        private NativeArray<SpotSearch> _search;
        private NativeArray<float3> _hull;
        private NativeArray<SpotSearch.Spot> _tried;
        private NativeArray<SpotSearch.Spot> _result;
        private NativeArray<int> _round;
        private JobHandle _job;

        internal bool Running => _round.IsCreated;
        internal bool Done => Running && _job.IsCompleted;

        internal SpotTask(ShipCatalog catalog, string id, ShipBlueprint ship, ShipBlueprint example, int count)
        {
            const Allocator Lasting = Allocator.Persistent;
            _search = new NativeArray<SpotSearch>(1, Lasting, NativeArrayOptions.UninitializedMemory);
            _hull = new NativeArray<float3>(SpotSearch.MostOnHull, Lasting, NativeArrayOptions.UninitializedMemory);
            _tried = new NativeArray<SpotSearch.Spot>(SpotSearch.MostPlaces, Lasting, NativeArrayOptions.UninitializedMemory);
            _result = new NativeArray<SpotSearch.Spot>(1, Lasting);
            _round = new NativeArray<int>(Round.Size, Lasting);
            _job = default;
            if (ship.Parts.Count + count > ShipBlueprint.MaxParts)
            {
                // The answer is there already: no place.
                return;
            }
            _search.AsSpan()[0] = SpotSearch.Of(catalog, id, ship, example, count);
            var most = _search.AsReadOnlySpan()[0].Places(SpotSearch.MostOnHull);
            _job = new PrepareJob { Search = _search, Hull = _hull, Round = _round }.Schedule();
            for (var i = 0; i < Looks; i++)
            {
                _job = new TryJob { Search = _search, Hull = _hull, Tried = _tried, Round = _round }.Schedule(most, 1, _job);
                _job = new PickJob { Search = _search, Hull = _hull, Tried = _tried, Round = _round, Result = _result }.Schedule(_job);
            }
            PartLibrary.Watch(_job);
            JobHandle.ScheduleBatchedJobs();
        }

        // Waits for the answer if it is not there yet.
        internal SpotSearch.Spot Finish()
        {
            _job.Complete();
            var spot = _result.AsReadOnlySpan()[0];
            _search.Dispose();
            _hull.Dispose();
            _tried.Dispose();
            _result.Dispose();
            _round.Dispose();
            this = default;
            return spot;
        }

        // Forgets the answer without waiting for it. What is under way ends after the places that are being tried.
        public void Dispose()
        {
            if (Running)
            {
                Volatile.Write(ref _round.AsSpan()[Round.Stopped], 1);
                _search.Dispose(_job);
                _hull.Dispose(_job);
                _tried.Dispose(_job);
                _result.Dispose(_job);
                _round.Dispose(_job);
            }
            this = default;
        }

        // What the jobs tell each other.
        private static class Round
        {
            // How many places there are, the next one to try, and the last one that anybody will ask for.
            internal const int Places = 0;
            internal const int Next = 1;
            internal const int Limit = 2;
            internal const int Stopped = 3;
            internal const int Size = 4;
        }

        [BurstCompile]
        private struct PrepareJob : IJob
        {
            internal NativeArray<SpotSearch> Search;
            internal NativeArray<float3> Hull;
            [NativeDisableContainerSafetyRestriction] internal NativeArray<int> Round;

            public void Execute()
            {
                ref var search = ref Search.AsSpan()[0];
                search.Prepare();
                Round[SpotTask.Round.Places] = search.Places(SpotSearch.HullPlaces(Hull.AsSpan()));
                Round[SpotTask.Round.Limit] = int.MaxValue;
            }
        }

        // One place at a time and the lowest number first, whichever worker is free. So the main thread never gets more than one
        // when it helps out.
        [BurstCompile]
        private struct TryJob : IJobParallelFor
        {
            [ReadOnly] internal NativeArray<SpotSearch> Search;
            [ReadOnly] internal NativeArray<float3> Hull;
            [NativeDisableParallelForRestriction] internal NativeArray<SpotSearch.Spot> Tried;
            // The main thread writes to it as well, to stop.
            [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction] internal NativeArray<int> Round;

            public void Execute(int index)
            {
                var round = Round.AsSpan();
                var place = Interlocked.Increment(ref round[SpotTask.Round.Next]) - 1;
                ref var limit = ref round[SpotTask.Round.Limit];
                if (place >= round[SpotTask.Round.Places] || place > Volatile.Read(ref limit) ||
                    Volatile.Read(ref round[SpotTask.Round.Stopped]) != 0)
                {
                    return;
                }
                ref readonly var search = ref Search.AsReadOnlySpan()[0];
                var spot = search.Try(place, Hull.AsReadOnlySpan());
                Tried.AsSpan()[place] = spot;
                var next = search.Limit(place, spot);
                for (var last = Volatile.Read(ref limit); next < last;)
                {
                    var seen = Interlocked.CompareExchange(ref limit, next, last);
                    last = seen == last ? next : seen;
                }
            }
        }

        [BurstCompile]
        private struct PickJob : IJob
        {
            internal NativeArray<SpotSearch> Search;
            [ReadOnly] internal NativeArray<float3> Hull;
            [ReadOnly] internal NativeArray<SpotSearch.Spot> Tried;
            internal NativeArray<SpotSearch.Spot> Result;
            [NativeDisableContainerSafetyRestriction] internal NativeArray<int> Round;

            public void Execute()
            {
                var round = Round.AsSpan();
                // An earlier look has the answer, or nobody wants one.
                if (round[SpotTask.Round.Places] == 0 || Volatile.Read(ref round[SpotTask.Round.Stopped]) != 0)
                {
                    return;
                }
                ref var search = ref Search.AsSpan()[0];
                ref var result = ref Result.AsSpan()[0];
                var tried = result.Tried;
                var hull = Hull.AsReadOnlySpan()[..search.OnHull(round[SpotTask.Round.Places])];
                result = search.Look(hull, Tried.AsReadOnlySpan());
                result.Tried += tried;
                (round[SpotTask.Round.Next], round[SpotTask.Round.Limit]) = (0, int.MaxValue);
                if (!search.LooksAgain(ref result))
                {
                    round[SpotTask.Round.Places] = 0;
                }
            }
        }
    }
}
