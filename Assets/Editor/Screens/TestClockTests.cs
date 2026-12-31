using System;
using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.Screens
{
    // A press (ClayTouchTests) and a trip (FastTripsNeverRattle) stay in real time too, so that a fault of the clock shows.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator AFlightInRealTimeGoesAsOnTheTestClock()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            var ship = Ship(World);
            var pace = 0.0;
            yield return FlyInRealTime(ship, found => pace = found);
            Assert.Greater(Math.Abs(pace), 0);

            var first = Time.frameCount;
            var from = 0;
            var (shown, real) = (0.0, 0.0);
            var (start, angle) = (0.0, 0.0);
            yield return TestClock.Trip(3, () =>
            {
                // The first frames may have begun before the clock.
                if (from == 0 && Time.frameCount >= first + 3)
                {
                    from = Time.frameCount;
                    (shown, real) = (Time.unscaledTimeAsDouble, Time.realtimeSinceStartupAsDouble);
                    (start, angle) = Course(ship);
                }
                return from != 0 && Time.frameCount >= from + 60;
            });
            var (end, turned) = Course(ship);
            Assert.AreEqual((Time.frameCount - from) * TestClock.Step, end - start, 0.001, "One frame of a phone each");
            Assert.AreEqual(pace, Turn(angle, turned) / (end - start), Math.Abs(pace) * 0.001, "The same orbit");
            Assert.AreEqual(Time.realtimeSinceStartupAsDouble - real, Time.unscaledTimeAsDouble - shown, 0.1,
                "Presses and tips keep the real pace");

            Assert.AreEqual(0, Time.captureDeltaTime, "The trip gave the clock back itself");
            var after = 0.0;
            yield return FlyInRealTime(ship, found => after = found);
            Assert.AreEqual(pace, after, Math.Abs(pace) * 0.001, "Real time goes on as before the trip");
        }

        [UnityTest]
        public IEnumerator ATripThatTakesTooLongForAPhoneFailsAndPutsTheClockBack()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            var first = Time.frameCount;
            var trip = TestClock.Trip(2, () => false);
            var failed = "";
            while (failed == "")
            {
                try
                {
                    Assert.IsTrue(trip.MoveNext(), "It cannot arrive");
                }
                catch (TimeoutException late)
                {
                    failed = late.Message;
                }
                if (failed == "")
                {
                    Assert.AreEqual(TestClock.Step, Time.captureDeltaTime);
                    yield return null;
                }
            }
            StringAssert.Contains("within 2 s of a phone", failed);
            Assert.That(Time.frameCount - first, Is.InRange(119, 123));
            Assert.AreEqual(0, Time.captureDeltaTime);
        }

        // As the framework does with a test that logs an error, takes too long or is cancelled.
        [UnityTest]
        public IEnumerator ADroppedTripLeavesNoClockBehind()
        {
            var usual = (Time.captureDeltaTime, Application.targetFrameRate);
            yield return new EnterPlayMode();
            Drop();
            yield return new ExitPlayMode();
            Assert.AreEqual(usual, (Time.captureDeltaTime, Application.targetFrameRate), "Play Mode ended");

            yield return new EnterPlayMode();
            Drop();
            yield return null;
            yield return null;
            Assert.AreEqual(TestClock.Step, Time.captureDeltaTime, "The run goes on");
            TestClock.Watch(false);
            Assert.AreEqual(usual, (Time.captureDeltaTime, Application.targetFrameRate), "The run ended, in Play Mode still");

            Drop();
            yield return TestClock.Trip(1, () => true);
            Assert.AreEqual(usual, (Time.captureDeltaTime, Application.targetFrameRate), "The next trip takes nothing over");

            TestClock.Hold(0, 60);
            var during = 0;
            yield return TestClock.Trip(1, () =>
            {
                during = Application.targetFrameRate;
                return true;
            });
            Assert.AreEqual(usual.targetFrameRate, during, "Nor a frame rate left behind");

            TestClock.Hold(0, 60);
            Assert.AreEqual(60, Application.targetFrameRate);
            yield return new ExitPlayMode();
            Assert.AreEqual(usual, (Time.captureDeltaTime, Application.targetFrameRate), "The frame rate goes back too");
        }

        private static void Drop()
        {
            Assert.IsTrue(TestClock.Trip(60, () => false).MoveNext());
            Assert.AreEqual(TestClock.Step, Time.captureDeltaTime);
        }

        // A second at the rate of a phone. The world leaves out what a slow frame takes beyond its longest step.
        private static IEnumerator FlyInRealTime(Unity.Entities.Entity ship, Action<double> pace)
        {
            TestClock.Hold(0, 60);
            // The editor also steps between two frames, and the first ones may have begun on another clock.
            var first = Time.frameCount;
            while (Time.frameCount < first + 3)
            {
                yield return null;
            }
            var longest = Math.Min(Time.maximumDeltaTime, Unity.Entities.World.DefaultGameObjectInjectionWorld.MaximumDeltaTime);
            var (start, angle) = Course(ship);
            var until = Time.realtimeSinceStartup + 1;
            var frame = Time.frameCount;
            var passed = 0.0;
            var frames = 0;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                if (Time.frameCount != frame)
                {
                    Assert.AreEqual(frame + 1, Time.frameCount, "A frame went by unseen");
                    frame = Time.frameCount;
                    passed += Math.Min(Time.unscaledDeltaTime, longest);
                    frames++;
                }
            }
            TestClock.Release();
            var (end, turned) = Course(ship);
            Assert.Greater(frames, 0);
            Assert.AreEqual(passed, end - start, 0.01, "The simulation keeps pace with the real clock");
            pace(Turn(angle, turned) / (end - start));
        }

        private static double Turn(double from, double to)
        {
            return Math.IEEERemainder(to - from, 2 * Math.PI);
        }

        private static (double Time, double Angle) Course(Unity.Entities.Entity ship)
        {
            return (Unity.Entities.World.DefaultGameObjectInjectionWorld.Time.ElapsedTime, World.GetComponentData<Orbiter>(ship).CurrentAngle);
        }
    }
}
