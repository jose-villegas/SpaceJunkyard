using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // How long a test waits in real time. The game and its panels only go on from frame to frame, and a PC that is busy with
    // other work may draw one in seconds. So a wait is over once its seconds have passed and a slow machine would have drawn
    // its frames, or once no frame comes at all.
    internal sealed class Patience
    {
        // At this rate or a higher one only the seconds count.
        internal const int FramesPerSecond = 20;

        private readonly float _seconds;
        private readonly float _began;
        private readonly int _first;
        private float _drawn;
        private int _frame;

        internal Patience(float seconds) : this(seconds, Time.realtimeSinceStartup, Time.frameCount)
        {
        }

        internal Patience(float seconds, float now, int frame)
        {
            _seconds = seconds;
            _began = _drawn = now;
            _first = _frame = frame;
        }

        internal static IEnumerator Until(float seconds, Func<bool> done, string file, int line)
        {
            var patience = new Patience(seconds);
            while (!done())
            {
                patience.Check($"The game did not reach the state expected at {Path.GetFileName(file)}:{line}");
                yield return null;
            }
        }

        internal void Check(string what)
        {
            if (IsOver())
            {
                throw new TimeoutException($"{what}. Waited {Time.realtimeSinceStartup - _began:F1} s and {_frame - _first} frames for {_seconds} s");
            }
        }

        internal bool IsOver()
        {
            return IsOver(Time.realtimeSinceStartup, Time.frameCount);
        }

        // Expects to be asked again and again.
        internal bool IsOver(float now, int frame)
        {
            if (frame != _frame)
            {
                (_frame, _drawn) = (frame, now);
            }
            return now - _drawn > TestClock.Hang || now - _began >= _seconds && frame - _first >= FramesPerSecond * _seconds;
        }
    }
}
