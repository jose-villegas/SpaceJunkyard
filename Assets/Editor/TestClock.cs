using System;
using System.Collections;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Waits for the simulation without waiting for the real clock: every frame is one frame of a phone long for the world,
    // however soon this machine has drawn it. Nothing is skipped. Time without a scale goes on as ever, so presses, tips, the
    // camera and sound keep their real pace. Wait for those with Within.
    internal static class TestClock
    {
        internal const float Step = 1f / 60;
        // Only ends a test whose frames do not come at all.
        private const float Hang = 300;

        // The limit is in seconds of a phone, so the world may not take longer than before just because it is drawn sooner.
        internal static IEnumerator Trip(float seconds, Func<bool> done, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            var before = Time.captureDeltaTime;
            var first = Time.frameCount;
            var began = Time.realtimeSinceStartup;
            Time.captureDeltaTime = Step;
            try
            {
                while (!done())
                {
                    var flown = (Time.frameCount - first) * Step;
                    var real = Time.realtimeSinceStartup - began;
                    if (flown > seconds || real > Hang)
                    {
                        throw new TimeoutException($"The world did not reach the state expected at {Path.GetFileName(file)}:{line} " +
                            $"within {seconds} s of a phone, {real:F1} s here");
                    }
                    yield return null;
                }
            }
            finally
            {
                Time.captureDeltaTime = before;
            }
        }
    }
}
