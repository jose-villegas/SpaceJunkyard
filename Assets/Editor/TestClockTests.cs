using System;
using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.World.Dynamics.Orbiting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests
{
    // A press (ClayTouchTests) and a trip (FastTripsNeverRattle) stay in real time too, so that a fault of the clock shows.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator AFlightInRealTimeGoesAsOnTheTestClock()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            var ship = Ship(World);
            var rate = Application.targetFrameRate;
            Application.targetFrameRate = 60;
            var real = Time.realtimeSinceStartupAsDouble;
            var (start, angle) = Course(ship);
            yield return Wait(1);
            var (end, turned) = Course(ship);
            real = Time.realtimeSinceStartupAsDouble - real;
            Application.targetFrameRate = rate;
            Assert.AreEqual(real, end - start, 0.1, "The simulation keeps pace with the real clock");
            var pace = Turn(angle, turned) / (end - start);
            Assert.Greater(Math.Abs(pace), 0);

            var first = Time.frameCount;
            var from = 0;
            var shown = 0f;
            yield return TestClock.Trip(3, () =>
            {
                // The first frames may have begun before the clock.
                if (from == 0 && Time.frameCount >= first + 3)
                {
                    from = Time.frameCount;
                    shown = Time.unscaledTime;
                    real = Time.realtimeSinceStartupAsDouble;
                    (start, angle) = Course(ship);
                }
                return from != 0 && Time.frameCount >= from + 60;
            });
            (end, turned) = Course(ship);
            Assert.AreEqual((Time.frameCount - from) * TestClock.Step, end - start, 0.001, "One frame of a phone each");
            Assert.AreEqual(pace, Turn(angle, turned) / (end - start), Math.Abs(pace) * 0.001, "The same orbit");
            Assert.AreEqual(Time.realtimeSinceStartupAsDouble - real, Time.unscaledTime - shown, 0.1, "Presses and tips keep the real pace");
        }

        [UnityTest]
        public IEnumerator ATripThatTakesTooLongForAPhoneFailsAndPutsTheClockBack()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("SampleScene");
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
