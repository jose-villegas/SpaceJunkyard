using System;
using System.Collections;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace SpaceJunkyard.Tests
{
    internal static class NoGarbage
    {
        internal static void InFrames(int count, Action<int> run)
        {
            // A disabled recorder must fail the test, even when the measured loop makes no garbage.
            Assert.That(() => GC.KeepAlive(new byte[64]), Is.AllocatingGCMemory(), "GC.Alloc missed a known allocation");
            Assert.That(() =>
            {
                for (var i = 0; i < count; i++)
                {
                    run(i);
                }
            }, Is.Not.AllocatingGCMemory());
        }
    }

    // Waits for the simulation without waiting for the real clock: every frame is one frame of a phone long for the world,
    // however soon this machine has drawn it. Nothing is skipped. Time without a scale goes on as ever, so presses, tips and
    // sound keep their real pace. Wait for those with Within. What follows the scaled time goes with the world, as does the
    // camera's glide to its ship.
    internal static class TestClock
    {
        internal const float Step = 1f / 60;
        // Only ends a test whose frames stop coming. The framework gives up on any test after 180 s.
        private const float Hang = 150;

        // What this editor had before, while something is held.
        private static (float Step, int Rate)? _usual;

        // The limit is in seconds of a phone, so the world may not take longer than before just because it is drawn sooner.
        internal static IEnumerator Trip(float seconds, Func<bool> done, float step = Step,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            Hold(step);
            var began = Time.realtimeSinceStartup;
            var first = Time.frameCount;
            var (frame, drawn) = (first, began);
            try
            {
                while (!done())
                {
                    var now = Time.realtimeSinceStartup;
                    if (Time.frameCount != frame)
                    {
                        (frame, drawn) = (Time.frameCount, now);
                    }
                    if ((frame - first) * step > seconds || now - drawn > Hang)
                    {
                        throw new TimeoutException($"The world did not reach the state expected at {Path.GetFileName(file)}:{line} " +
                            $"within {seconds} s of a phone, {now - began:F1} s and {frame - first} frames here");
                    }
                    yield return null;
                }
            }
            finally
            {
                Release();
            }
        }

        // The framework drops a test that logs an error, takes too long or is cancelled, without its finally. So this also
        // ends with the Play Mode and with the run, whoever is left to say so.
        internal static void Hold(float step, int? rate = null)
        {
            Release();
            _usual = (Time.captureDeltaTime, Application.targetFrameRate);
            Time.captureDeltaTime = step;
            Application.targetFrameRate = rate ?? _usual.Value.Rate;
            EditorApplication.playModeStateChanged += Watch;
            EditorApplication.update += Watch;
        }

        internal static void Release()
        {
            EditorApplication.playModeStateChanged -= Watch;
            EditorApplication.update -= Watch;
            if (_usual is var (step, rate))
            {
                _usual = null;
                Time.captureDeltaTime = step;
                Application.targetFrameRate = rate;
            }
        }

        internal static void Watch(bool runActive)
        {
            if (!runActive)
            {
                Release();
            }
        }

        private static void Watch()
        {
            Watch(TestRunPreferences.IsRunActive);
        }

        private static void Watch(PlayModeStateChange change)
        {
            if (change is PlayModeStateChange.ExitingPlayMode or PlayModeStateChange.EnteredEditMode)
            {
                Release();
            }
        }
    }
}
