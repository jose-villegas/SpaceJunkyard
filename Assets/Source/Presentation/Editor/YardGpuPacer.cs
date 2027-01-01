using System;
using System.Diagnostics;
using System.Linq;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Editor
{
    // How much of its time the card works for the bake. Full leaves no rest, for when nobody else needs the card.
    internal enum YardGpuShare { Low, Normal, Full }

    internal enum YardGpuStage { Trace, Noise, Color, Key, Read, Warm }

    internal readonly struct YardGpuWork
    {
        internal readonly AsyncGPUReadbackRequest Readback;
        internal readonly YardGpuStage Stage;
        internal readonly int Units;
        private readonly long _started;
        private readonly Action<AsyncGPUReadbackRequest> _consume;

        internal YardGpuWork(AsyncGPUReadbackRequest readback, long started, YardGpuStage stage, int units,
            Action<AsyncGPUReadbackRequest> consume)
        {
            (Readback, _started, Stage, Units, _consume) = (readback, started, stage, units, consume);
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
        internal const double MillisecondsPerSecond = 1000;
        private const double TargetMilliseconds = 15;
        private const string Beginning = "the start";
        private const int NormalPause = 1;
        private const int LowPause = 3;
        private readonly int[] _next = new int[(int)YardGpuStage.Read];
        private readonly int[] _asked = new int[(int)YardGpuStage.Read];
        private readonly double[] _slowest = new double[(int)YardGpuStage.Read];
        private readonly double[] _longest = new double[(int)YardGpuStage.Read + 1];
        private readonly string[] _worst = new string[(int)YardGpuStage.Read + 1];
        private readonly int _pause;
        private string _place = Beginning;
        private long _nextSubmit;
        internal double Longest { get; private set; }
        // The slowest dispatch of each stage, with its size and where it was.
        internal string Report => string.Join("; ", _worst.Where(worst => worst != null));
        internal double Pause { get; private set; }
        internal bool Rests => _pause > 0;
        internal long FinishedPaths { get; private set; }
        internal bool CanSubmit => Stopwatch.GetTimestamp() >= _nextSubmit;

        internal YardGpuPacer(YardGpuShare share)
        {
            _pause = share switch { YardGpuShare.Low => LowPause, YardGpuShare.Full => 0, _ => NormalPause };
            Array.Fill(_next, 1);
        }

        // Starts a chunk. Its slowest dispatch sizes the next one, not the last, in which few paths are left.
        internal int Units(YardGpuStage stage, int remaining)
        {
            _slowest[(int)stage] = 0;
            _asked[(int)stage] = _next[(int)stage];
            return Math.Min(remaining, _next[(int)stage]);
        }

        // Another place may be far denser than the last one, so its first work is at most half as large.
        internal void Enter(string place)
        {
            _place = place;
            _next[(int)YardGpuStage.Trace] = Math.Max(1, _next[(int)YardGpuStage.Trace] / 2);
        }

        internal void CountPaths(int count) => FinishedPaths += count;

        internal void Complete(YardGpuWork work)
        {
            Record(work.Stage, work.Units, work.Wait(), work.Readback.hasError);
            work.Consume();
        }

        internal void Record(YardGpuStage stage, int units, double elapsed, bool failed)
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
            if (failed)
            {
                throw new InvalidOperationException($"Yard bake stopped in {stage}: GPU device lost or readback failed. " +
                    "No more work was submitted; completed tiles are saved.");
            }
            // A warm-up has no pixels to work on. Its time is the shader compiler's.
            if (elapsed >= StopMilliseconds && stage != YardGpuStage.Warm)
            {
                throw new TimeoutException($"Yard bake stopped in {stage}: the GPU took {elapsed:F1} ms, the limit is {StopMilliseconds:F0} ms. " +
                    "No more work was submitted; completed tiles are saved.");
            }
            if (paced)
            {
                var at = (int)stage;
                _slowest[at] = Math.Max(_slowest[at], elapsed);
                var rate = Math.Min(2, TargetMilliseconds / Math.Max(1, _slowest[at]));
                // The short rest of a tile says nothing against the size before it, unless it was slow.
                _next[at] = rate >= 1 && units < _asked[at] ? _asked[at] : Math.Max(1, (int)Math.Floor(units * rate));
            }
            Pause = elapsed * _pause;
            _nextSubmit = Stopwatch.GetTimestamp() + (long)Math.Ceiling(Pause * Stopwatch.Frequency / MillisecondsPerSecond);
        }
    }
}
