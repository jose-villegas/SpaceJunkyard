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

    // Measure submit-to-fence time, including queueing and readback. So work of other programs counts too. A slow step
    // pauses the bake; only what looks like a danger of its own ends it.
    internal sealed class YardGpuPacer
    {
        internal const double SlowMilliseconds = 100;
        // Windows resets the driver after two seconds.
        internal const double NearResetMilliseconds = 1000;
        internal const double EmptyMilliseconds = 20;
        internal const double NotedMilliseconds = 30;
        internal const double ShortestPauseMilliseconds = 5000;
        internal const double LongestPauseMilliseconds = 60000;
        // So long without a slow step, and the pieces may be twice as large.
        internal const double CalmMilliseconds = 10000;
        internal const int Pieces = 4;
        internal const int LargestPiece = 2048;
        internal const double MillisecondsPerSecond = 1000;
        private const double TargetMilliseconds = 15;
        private const int MostNearReset = 2;
        private const string Beginning = "the start";
        private const string NothingBefore = "nothing that large went well there before";
        private const string FreeAgain = "the card answered quickly right after it";
        private const string Saved = "No more work was submitted; completed tiles are saved.";
        private const int NormalPause = 1;
        private const int LowPause = 3;
        private readonly int[] _next = new int[(int)YardGpuStage.Read];
        private readonly int[] _asked = new int[(int)YardGpuStage.Read];
        private readonly double[] _slowest = new double[(int)YardGpuStage.Read];
        private readonly double[] _longest = new double[(int)YardGpuStage.Read + 1];
        private readonly string[] _worst = new string[(int)YardGpuStage.Read + 1];
        // Trace steps of this place whose whole chunk stayed within the target: the latest one of at least each size, largest first.
        private readonly List<(int Units, double Milliseconds, DateTime At)> _good = new();
        private readonly Func<double> _clock;
        private readonly int _pause;
        private string _place = Beginning;
        private double _nextSubmit, _calmSince, _paused;
        private double _nextPause = ShortestPauseMilliseconds;
        private int _nearReset;
        private (YardGpuStage Stage, int First, int End, bool Small, string Note) _slow;
        private bool _judged;
        // A small piece that was slow although the card was free right after it. Once more on its pixels ends the bake.
        private (YardGpuStage Stage, int First, int End)? _doubt;
        internal double Longest { get; private set; }
        // The slowest dispatch of each stage, with its size and where it was, and how long the bake was paused.
        internal string Report => string.Join("; ", _worst.Where(worst => worst != null)
            .Concat(Pauses == 0 ? Array.Empty<string>() : new[] { FormattableString.Invariant($"{Pauses} pauses, {_paused / MillisecondsPerSecond:F0} s in all") }));
        internal double Pause { get; private set; }
        internal int Pauses { get; private set; }
        internal bool Rests => _pause > 0;
        internal long FinishedPaths { get; private set; }
        internal bool CanSubmit => _clock() >= _nextSubmit;
        // The next work has to be an empty one.
        internal bool Asks { get; private set; }
        // The largest trace step for now. Without a limit, unless one was slow not long ago.
        internal int Most { get; private set; } = int.MaxValue;

        // The clock counts milliseconds.
        internal YardGpuPacer(YardGpuShare share, Func<double> clock = null)
        {
            _clock = clock ?? (() => Stopwatch.GetTimestamp() * MillisecondsPerSecond / Stopwatch.Frequency);
            _pause = share switch { YardGpuShare.Low => LowPause, YardGpuShare.Full => 0, _ => NormalPause };
            Array.Fill(_next, 1);
        }

        // For a loop that does not ask CanSubmit. None can send work during a pause.
        internal void AwaitTurn()
        {
            while (!CanSubmit)
            {
                Thread.Sleep(1);
            }
        }

        // Starts a chunk. Its slowest dispatch sizes the next one, not the last, in which few paths are left.
        internal int Units(YardGpuStage stage, int remaining)
        {
            _slowest[(int)stage] = 0;
            _asked[(int)stage] = stage == YardGpuStage.Trace ? Math.Min(Most, _next[(int)stage]) : _next[(int)stage];
            return Math.Min(remaining, _asked[(int)stage]);
        }

        // Another place may be far denser than the last one, so its first work is at most half as large.
        internal void Enter(string place)
        {
            _place = place;
            _good.Clear();
            _next[(int)YardGpuStage.Trace] = Math.Max(1, _next[(int)YardGpuStage.Trace] / 2);
            _doubt = _doubt?.Stage == YardGpuStage.Trace ? null : _doubt;
        }

        internal void CountPaths(int count) => FinishedPaths += count;

        internal void Complete(YardGpuWork work)
        {
            Record(work.Stage, work.Units, work.Wait(), work.Readback.hasError, work.First);
            work.Consume();
        }

        internal void Record(YardGpuStage stage, int units, double elapsed, bool failed, int first = 0)
        {
            Keep(stage, units, elapsed);
            if (failed)
            {
                throw new InvalidOperationException($"Yard bake stopped in {stage}: GPU device lost or readback failed. {Saved}");
            }
            if (stage == YardGpuStage.Empty)
            {
                Answer(elapsed);
                return;
            }
            // A warm-up has no pixels to work on. Its time is the shader compiler's.
            if (stage == YardGpuStage.Warm)
            {
                Rest(elapsed * _pause);
                return;
            }
            if (elapsed >= SlowMilliseconds)
            {
                Shrink(stage, units, elapsed, first);
                return;
            }
            if (elapsed > NotedMilliseconds)
            {
                Debug.Log(Note(stage, units, elapsed, first));
            }
            if (stage < YardGpuStage.Read)
            {
                Size(stage, units, elapsed);
            }
            if (_doubt?.Stage == stage && !Doubted(stage, first, first + units))
            {
                _doubt = null;
            }
            // A short rest of a tile does not show whether the limit holds anything back.
            if (stage != YardGpuStage.Trace || units >= _asked[(int)stage])
            {
                GrowBack();
            }
            Rest(elapsed * _pause);
        }

        private void Keep(YardGpuStage stage, int units, double elapsed)
        {
            if (stage < YardGpuStage.Read)
            {
                Longest = Math.Max(Longest, elapsed);
            }
            if (stage <= YardGpuStage.Read && elapsed > _longest[(int)stage])
            {
                _longest[(int)stage] = elapsed;
                _worst[(int)stage] = FormattableString.Invariant($"{stage} {elapsed:F1} ms for {units} at {_place}");
            }
        }

        private void Size(YardGpuStage stage, int units, double elapsed)
        {
            var at = (int)stage;
            _slowest[at] = Math.Max(_slowest[at], elapsed);
            var rate = Math.Min(2, TargetMilliseconds / Math.Max(1, _slowest[at]));
            // The short rest of a tile says nothing against the size before it, unless it was slow.
            _next[at] = rate >= 1 && units < _asked[at] ? Math.Max(_next[at], _asked[at]) : Math.Max(1, (int)Math.Floor(units * rate));
            if (stage == YardGpuStage.Trace && _slowest[at] <= TargetMilliseconds)
            {
                _good.RemoveAll(good => good.Units <= units);
                _good.Add((units, elapsed, DateTime.Now));
            }
        }

        private void Rest(double milliseconds)
        {
            Pause = milliseconds;
            _nextSubmit = _clock() + Pause;
        }

        // The work of a slow step is done and counts. The card is asked for nothing at once, which tells whose work was slow.
        private void Shrink(YardGpuStage stage, int units, double elapsed, int first)
        {
            var note = Note(stage, units, elapsed, first);
            _nearReset += elapsed >= NearResetMilliseconds ? 1 : 0;
            if (_nearReset > MostNearReset)
            {
                throw new TimeoutException($"Yard bake stopped in {stage}: {_nearReset} steps came near the time after which Windows resets the card. {note} {Saved}");
            }
            _slow = (stage, first, first + units, Most < int.MaxValue, note);
            if (stage < YardGpuStage.Read)
            {
                _next[(int)stage] = Math.Max(1, units / Pieces);
            }
            Most = Math.Min(Math.Min(Most, LargestPiece), stage == YardGpuStage.Trace ? _next[(int)stage] : LargestPiece);
            (Asks, _judged) = (true, false);
            Rest(0);
        }

        private void Answer(double elapsed)
        {
            var busy = elapsed >= EmptyMilliseconds;
            if (!_judged && !busy && _slow.Small)
            {
                Doubt();
            }
            if (_judged && !busy)
            {
                Asks = false;
                _calmSince = _clock();
                Rest(elapsed * _pause);
                return;
            }
            _judged = true;
            var reason = busy ? FormattableString.Invariant($"the card is busy with other programs, {elapsed:F1} ms for no work") : FreeAgain;
            Debug.Log(FormattableString.Invariant($"Yard bake pauses for {_nextPause / MillisecondsPerSecond:F0} s: {reason}. {_slow.Note}"));
            ++Pauses;
            _paused += _nextPause;
            Rest(_nextPause);
            _nextPause = Math.Min(LongestPauseMilliseconds, _nextPause * 2);
        }

        private void Doubt()
        {
            // Only trace steps come back to the same pixels. In the other stages the next step counts.
            if (_doubt?.Stage == _slow.Stage && (_slow.Stage != YardGpuStage.Trace || Doubted(_slow.Stage, _slow.First, _slow.End)))
            {
                throw new TimeoutException($"Yard bake stopped in {_slow.Stage}: a small piece was slow twice while the card was free. {_slow.Note} {Saved}");
            }
            _doubt = (_slow.Stage, _slow.First, _slow.End);
        }

        private bool Doubted(YardGpuStage stage, int first, int end) =>
            stage == YardGpuStage.Trace && _doubt is { } doubt && first < doubt.End && end > doubt.First;

        private void GrowBack()
        {
            if (Most == int.MaxValue || _clock() - _calmSince < CalmMilliseconds)
            {
                return;
            }
            _calmSince = _clock();
            if (Most < _next[(int)YardGpuStage.Trace])
            {
                Most *= 2;
                return;
            }
            // The limit no longer holds anything back, so all is as before the first slow step.
            (Most, _nextPause, _nearReset, _doubt) = (int.MaxValue, ShortestPauseMilliseconds, 0, null);
        }

        private string Note(YardGpuStage stage, int units, double elapsed, int first)
        {
            var good = stage == YardGpuStage.Trace ? _good.FindLast(each => each.Units >= units) : default;
            var before = good.Units == 0 ? NothingBefore :
                FormattableString.Invariant($"{good.Units} went well there in {good.Milliseconds:F1} ms at {good.At:HH:mm:ss.fff}");
            return FormattableString.Invariant($"Yard step at {DateTime.Now:HH:mm:ss.fff}: {stage} {elapsed:F1} ms for {units}, number {first} to {first + units - 1}, at {_place}; {before}.");
        }
    }
}
