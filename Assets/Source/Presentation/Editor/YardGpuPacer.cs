using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SpaceJunkyard.Presentation.Editor
{
    // How much of its time the card works for the bake. Full leaves no rest, for when nobody else needs the card.
    internal enum YardGpuShare { Low, Normal, Full }

    // Empty asks the card for nothing, to see whether it is free.
    internal enum YardGpuStage { Trace, Noise, Color, Key, Read, Warm, Empty }

    internal readonly struct YardGpuWork
    {
        internal readonly AsyncGPUReadbackRequest Readback;
        internal readonly YardGpuStage Stage;
        internal readonly int Units;
        // The first of the units, counted from the start of the place the pacer was told.
        internal readonly int First;
        private readonly long _started;
        private readonly Action<AsyncGPUReadbackRequest> _consume;

        internal YardGpuWork(AsyncGPUReadbackRequest readback, long started, YardGpuStage stage, int units, int first,
            Action<AsyncGPUReadbackRequest> consume)
        {
            (Readback, _started, Stage, Units, First, _consume) = (readback, started, stage, units, first, consume);
        }

        // Blocks until the card has answered. Nothing else can be submitted meanwhile, and no editor frame is counted as GPU time.
        internal double Wait()
        {
            Readback.WaitForCompletion();
            return (Stopwatch.GetTimestamp() - _started) * YardGpuPacer.MillisecondsPerSecond / Stopwatch.Frequency;
        }

        internal void Consume() => _consume?.Invoke(Readback);
    }

    // Measure submit-to-fence time, including queueing and readback. This is deliberately more
    // conservative than an on-GPU timestamp and also detects a driver that stops responding.
    internal sealed class YardGpuPacer
    {
        internal const double StopMilliseconds = 100;
        // After a slow step that was forgiven, for the rest of the bake.
        internal const double StrictMilliseconds = 50;
        // A longer step is never forgiven.
        internal const double ForgivenMilliseconds = 300;
        internal const double EmptyMilliseconds = 20;
        internal const double NotedMilliseconds = 30;
        internal const double SlowPauseMilliseconds = 5000;
        internal const int Pieces = 4;
        internal const int LargestPiece = 2048;
        internal const double MillisecondsPerSecond = 1000;
        private const double TargetMilliseconds = 15;
        private const string Beginning = "the start";
        private const string NothingBefore = "nothing that large went well there before";
        private const int NormalPause = 1;
        private const int LowPause = 3;
        private readonly int[] _next = new int[(int)YardGpuStage.Read];
        private readonly int[] _asked = new int[(int)YardGpuStage.Read];
        private readonly double[] _slowest = new double[(int)YardGpuStage.Read];
        private readonly double[] _longest = new double[(int)YardGpuStage.Read + 1];
        private readonly string[] _worst = new string[(int)YardGpuStage.Read + 1];
        // Trace steps of this place whose whole chunk stayed within the target: the latest one of at least each size, largest first.
        private readonly List<(int Units, double Milliseconds, DateTime At)> _good = new();
        private readonly int _pause;
        private string _place = Beginning;
        private long _nextSubmit;
        private YardSlowStep _slowStep;
        private double _limit = StopMilliseconds;
        private int _most = int.MaxValue;
        private int _mostAfter;
        internal double Longest { get; private set; }
        // The slowest dispatch of each stage, with its size and where it was.
        internal string Report => string.Join("; ", _worst.Where(worst => worst != null));
        internal double Pause { get; private set; }
        internal bool Rests => _pause > 0;
        internal long FinishedPaths { get; private set; }
        internal bool CanSubmit => Stopwatch.GetTimestamp() >= _nextSubmit;
        // A slow step was forgiven, and the pixels it worked on have not been finished in small pieces yet.
        internal bool InDoubt { get; private set; }

        internal YardGpuPacer(YardGpuShare share)
        {
            _pause = share switch { YardGpuShare.Low => LowPause, YardGpuShare.Full => 0, _ => NormalPause };
            Array.Fill(_next, 1);
        }

        // Without this no slow step is forgiven. One that was forgiven before the bake was started again counts.
        internal void Remember(YardSlowStep slowStep)
        {
            _slowStep = slowStep;
            if (slowStep.Used)
            {
                _limit = StrictMilliseconds;
                _most = AtMostAfter(slowStep.Units);
            }
        }

        // For a loop that does not ask CanSubmit. None can send work during a pause.
        internal void AwaitTurn()
        {
            while (!CanSubmit)
            {
                Thread.Sleep(1);
            }
        }

        // The pixels of the slow step are finished.
        internal void Trust() => (InDoubt, _most) = (false, _mostAfter);

        // The slow step was the last one of its paths, so nothing shows whether its pixels are heavy.
        internal void StopUntested() =>
            throw new TimeoutException($"Yard bake stopped in {YardGpuStage.Trace}: after a slow step none of its paths was left to test its pixels with. " +
                "No more work was submitted; completed tiles are saved.");

        // Starts a chunk. Its slowest dispatch sizes the next one, not the last, in which few paths are left.
        internal int Units(YardGpuStage stage, int remaining)
        {
            _slowest[(int)stage] = 0;
            _asked[(int)stage] = stage == YardGpuStage.Trace ? Math.Min(_most, _next[(int)stage]) : _next[(int)stage];
            return Math.Min(remaining, _asked[(int)stage]);
        }

        // Another place may be far denser than the last one, so its first work is at most half as large.
        internal void Enter(string place)
        {
            _place = place;
            _good.Clear();
            _next[(int)YardGpuStage.Trace] = Math.Max(1, _next[(int)YardGpuStage.Trace] / 2);
        }

        internal void CountPaths(int count) => FinishedPaths += count;

        internal void Complete(YardGpuWork work)
        {
            Record(work.Stage, work.Units, work.Wait(), work.Readback.hasError, work.First);
            work.Consume();
        }

        internal void Record(YardGpuStage stage, int units, double elapsed, bool failed, int first = 0)
        {
            var paced = stage < YardGpuStage.Read;
            if (paced)
            {
                Longest = Math.Max(Longest, elapsed);
            }
            if (stage <= YardGpuStage.Read && elapsed > _longest[(int)stage])
            {
                _longest[(int)stage] = elapsed;
                _worst[(int)stage] = FormattableString.Invariant($"{stage} {elapsed:F1} ms for {units} at {_place}");
            }
            if (elapsed > NotedMilliseconds && stage != YardGpuStage.Warm)
            {
                Debug.Log(Note(stage, units, elapsed, first));
            }
            if (failed)
            {
                throw new InvalidOperationException($"Yard bake stopped in {stage}: GPU device lost or readback failed. " +
                    "No more work was submitted; completed tiles are saved.");
            }
            // A warm-up has no pixels to work on. Its time is the shader compiler's.
            var limit = stage == YardGpuStage.Empty ? EmptyMilliseconds : _limit;
            var slow = elapsed >= limit && stage != YardGpuStage.Warm;
            if (slow && !Forgivable(stage, units, elapsed))
            {
                throw new TimeoutException($"Yard bake stopped in {stage}: the GPU took {elapsed:F1} ms, the limit is {limit:F0} ms. " +
                    "No more work was submitted; completed tiles are saved.");
            }
            if (slow)
            {
                Forgive(units, Note(stage, units, elapsed, first));
                return;
            }
            if (paced)
            {
                var at = (int)stage;
                _slowest[at] = Math.Max(_slowest[at], elapsed);
                var rate = Math.Min(2, TargetMilliseconds / Math.Max(1, _slowest[at]));
                // The short rest of a tile says nothing against the size before it, unless it was slow.
                _next[at] = rate >= 1 && units < _asked[at] ? _asked[at] : Math.Max(1, (int)Math.Floor(units * rate));
                if (stage == YardGpuStage.Trace && _slowest[at] <= TargetMilliseconds)
                {
                    _good.RemoveAll(good => good.Units <= units);
                    _good.Add((units, elapsed, DateTime.Now));
                }
            }
            Rest(elapsed * _pause);
        }

        private void Rest(double milliseconds)
        {
            Pause = milliseconds;
            _nextSubmit = Stopwatch.GetTimestamp() + (long)Math.Ceiling(Pause * Stopwatch.Frequency / MillisecondsPerSecond);
        }

        // Once in a bake, and only if at least as many pixels of the same place went well before. Other pixels can be denser, so
        // the same ones are finished in small pieces next, and any of those that is slow ends the bake.
        private bool Forgivable(YardGpuStage stage, int units, double elapsed) =>
            stage == YardGpuStage.Trace && _slowStep is { Used: false } && !InDoubt && elapsed <= ForgivenMilliseconds &&
            units >= Pieces && GoodBefore(units).Units > 0;

        private void Forgive(int units, string note)
        {
            // Written first. Without the record the bake does not go on.
            _slowStep.Use(units, note);
            InDoubt = true;
            _limit = StrictMilliseconds;
            _mostAfter = AtMostAfter(units);
            _most = Math.Min(LargestPiece, units / Pieces);
            _next[(int)YardGpuStage.Trace] = _most;
            Rest(SlowPauseMilliseconds);
            Debug.Log($"Yard bake: one slow step is forgiven. After {SlowPauseMilliseconds / MillisecondsPerSecond:F0} s its pixels go on in pieces of {_most}, " +
                $"and from now on {StrictMilliseconds:F0} ms end the bake.");
        }

        private static int AtMostAfter(int units) => units < Pieces ? LargestPiece : units / 2;

        private (int Units, double Milliseconds, DateTime At) GoodBefore(int units) => _good.FindLast(good => good.Units >= units);

        private string Note(YardGpuStage stage, int units, double elapsed, int first)
        {
            var good = stage == YardGpuStage.Trace ? GoodBefore(units) : default;
            var before = good.Units == 0 ? NothingBefore :
                FormattableString.Invariant($"{good.Units} went well there in {good.Milliseconds:F1} ms at {good.At:HH:mm:ss.fff}");
            return FormattableString.Invariant($"Yard step at {DateTime.Now:HH:mm:ss.fff}: {stage} {elapsed:F1} ms for {units}, number {first} to {first + units - 1}, at {_place}; {before}.");
        }
    }
}
