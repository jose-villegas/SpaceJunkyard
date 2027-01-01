using System;
using System.Threading.Tasks;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // Loading and saving keep their times and results across screens. They never wait for the display.
    internal static class LoadingWork
    {
        private const string LoadingKey = "sign.loading.seen";
        private const string SavingKey = "sign.saving.seen";
        private static double _away;
        private static double? _pausedSince;

        internal static Channel Loading { get; private set; } = new(LoadingKey);
        internal static Channel Saving { get; private set; } = new(SavingKey);
        internal static Func<double> Clock { private get; set; } = RealTime;
        internal static double Now => Clock();
        internal static event Action Started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _away = 0;
            _pausedSince = null;
            Clock = RealTime;
            Loading = new Channel(LoadingKey);
            Saving = new Channel(SavingKey);
            Started = null;
        }

        internal static void Pause(bool paused)
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (paused)
            {
                _pausedSince ??= now;
            }
            else if (_pausedSince is { } since)
            {
                _away += now - since;
                _pausedSince = null;
            }
        }

        internal static Job StartLoading() => Track(Loading, false);

        internal static async Task<T> Save<T>(bool player, Func<Task<T>> work, Func<T, bool> stored)
        {
            using var job = Track(Saving, player);
            var answer = await work();
            job.End(stored(answer));
            return answer;
        }

        private static Job Track(Channel channel, bool immediate)
        {
            channel.Begin(Now, immediate);
            Started?.Invoke();
            return new Job(channel);
        }

        private static double RealTime() => (_pausedSince ?? Time.realtimeSinceStartupAsDouble) - _away;

        internal sealed class Job : IDisposable
        {
            private Channel _channel;

            internal Job(Channel channel) => _channel = channel;

            public void Dispose() => End(false);

            internal void End(bool done)
            {
                _channel?.End(done);
                _channel = null;
            }
        }

        internal sealed class Channel
        {
            private const float ShowDelay = 0.4f;
            private const float SeeWord = 2.5f;
            private const float LeastDots = 0.6f;
            private const float HoldCheck = 1;
            private const float HoldWordCheck = 2;

            private readonly string _seenKey;
            private double _started;
            private double _dotsSince;
            private int _readyFrame;
            private bool _immediate;
            private bool _remembered;

            internal int Pending { get; private set; }
            internal bool Visible { get; private set; }
            internal bool WithWord { get; private set; }
            internal bool Failed { get; private set; }
            internal double ShownAt { get; private set; }
            internal double CheckedAt { get; private set; } = double.PositiveInfinity;
            internal double FailedAt { get; private set; } = double.PositiveInfinity;
            internal double FadeAt => Math.Min(FailedAt, CheckedAt + (WithWord ? HoldWordCheck : HoldCheck));

            internal Channel(string seenKey) => _seenKey = seenKey;

            internal void Begin(double now, bool immediate)
            {
                if (Pending++ == 0)
                {
                    _started = now;
                    _dotsSince = now;
                    Failed = false;
                    _immediate = false;
                    CheckedAt = FailedAt = double.PositiveInfinity;
                }
                _immediate |= immediate;
                if (_immediate && !Visible)
                {
                    Show(now);
                }
            }

            internal void End(bool done)
            {
                Failed |= !done;
                _readyFrame = Time.frameCount;
                Pending--;
                if (Pending == 0 && !Visible)
                {
                    _immediate = false;
                }
            }

            internal void Tick(double now, float fadeSeconds)
            {
                if (Pending > 0 && !Visible && now - _started >= ShowDelay)
                {
                    Show(now);
                }
                if (!Visible)
                {
                    return;
                }
                Remember(now);
                if (Pending == 0 && Time.frameCount != _readyFrame)
                {
                    SetEnding(now);
                    Visible = now - FadeAt < fadeSeconds;
                }
            }

            private void Show(double now)
            {
                Visible = true;
                ShownAt = _dotsSince = now;
                WithWord = Preferences.Store.GetInt(_seenKey, 0) == 0;
                _remembered = !WithWord;
            }

            private void Remember(double now)
            {
                if (!_remembered && Math.Min(now, FadeAt) - ShownAt >= SeeWord)
                {
                    _remembered = true;
                    Preferences.Store.SetInt(_seenKey, 1);
                    Preferences.Store.Save();
                }
            }

            private void SetEnding(double now)
            {
                if (Failed)
                {
                    FailedAt = Math.Min(now, FailedAt);
                }
                else if (now - _dotsSince >= LeastDots)
                {
                    CheckedAt = Math.Min(now, CheckedAt);
                }
            }
        }
    }
}
