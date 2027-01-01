using NUnit.Framework;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Saves;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Flight
{
    public sealed class EngineFlameTests
    {
        private const float Frame = 0.02f;

        [Test]
        public void ANozzleIsDarkAtZeroAndLengthFollowsThrottle()
        {
            Assert.AreEqual(0, EngineNozzle.Length(0));
            var full = EngineNozzle.Length(1);
            Assert.AreEqual(full * 0.575f, EngineNozzle.Length(0.5f), 0.0001f);
            Assert.AreEqual(full * 0.15f, EngineNozzle.Length(0.0001f), 0.001f);
        }

        [TestCase(1)]
        [TestCase(120)]
        public void IgnitionAndCutUseVisualSecondsAndFreezeWhilePaused(int speed)
        {
            var exhaust = new EngineExhaust { Duration = 1.6f };
            const float GameBurn = 10;
            exhaust.Advance(Frame, -1, true, false);
            var ignition = exhaust.Shape(false);
            Assert.Greater(ignition.y, 0);
            Assert.Less(ignition.y, 1);
            Assert.IsTrue(exhaust.Retrograde);

            var age = 0f;
            while (age < 0.34f)
            {
                age += Frame;
                exhaust.Advance(Frame, 0, age * speed < GameBurn, false);
            }
            Assert.IsTrue(exhaust.Visible, "Even a burn that fits inside a fast step has a visible puff");
            var motion = exhaust.Shape(false);
            Assert.Greater(motion.y, ignition.y);
            exhaust.Advance(0, 0, false, true);
            Assert.AreEqual(motion, exhaust.Shape(false));
            Assert.AreEqual(new float4(0, 1, 1, 0), exhaust.Shape(true));

            exhaust.Advance(0.1f, 0, false, true);
            var cut = exhaust.Shape(false);
            Assert.Greater(cut.x, 0);
            Assert.Less(cut.z, 1);
            Assert.AreEqual(default(float4), exhaust.Shape(true));
            exhaust.Advance(0.2f, 0, false, true);
            Assert.AreEqual(default(float4), exhaust.Shape(false));
        }

        [Test]
        public void LoadingDuringBrakingStartsWithAnAlreadyGrownFlame()
        {
            var saved = new SavedFlight { Duration = 100, HalfBurn = 5, Elapsed = 99, FirstImpulse = 1, SecondImpulse = -1 };
            var flight = new OrbitTransfer(saved);
            Assert.IsTrue(flight.Burning);
            var exhaust = new EngineExhaust { Duration = 1.6f };
            exhaust.Relight(ShipFlight.Of(flight, default));
            Assert.IsTrue(exhaust.Retrograde);
            Assert.AreEqual(1, exhaust.Shape(false).y);
        }

        [TestCase(0.5)]
        [TestCase(2.0)]
        public void AtFastForwardARetrogradeArrivalOnlyShowsItsPuffWhileAligned(double gameStep)
        {
            const double Mass = 59721.68;
            const float At120 = 120;
            var orbit = new Orbiter(44);
            var flight = OrbitTransfer.PlanWithTurn(orbit, new Orbiter(44, 4.5), Mass, 1, 0, 0);
            var windows = flight.BurnWindows();
            flight.Advance(ref orbit, Mass, windows.z - 0.125);
            var exhaust = new EngineExhaust { Duration = 1.6f };
            var time = 0d;
            do
            {
                flight.Advance(ref orbit, Mass, gameStep);
                time += gameStep;
                var stage = ShipFlight.Of(flight, default);
                exhaust.Advance((float)(gameStep / At120), flight.BurnDeltaV, stage.Burning, false);
                exhaust.EndTail(stage.Burning, flight.Trim, false);
                Assert.AreEqual(flight.Burning, exhaust.Visible);
            } while (time < 2);

            Assert.AreEqual(0, flight.Remaining);
            Assert.That(flight.Trim, Is.InRange(0, math.PI_DBL - 0.01));
            Assert.Greater(exhaust.Remaining, 0, "Cutting the picture does not cut the sound timer");
        }

        [Test]
        public void AnAlignedPuffCanStayAfterCutoffButStopsWhenStationWorkBegins()
        {
            const double Mass = 59721.68;
            var orbit = new Orbiter(44);
            var flight = OrbitTransfer.PlanWithTurn(orbit, new Orbiter(44, 4.5), Mass, 1, 0, 0);
            flight.Advance(ref orbit, Mass, flight.Remaining);
            Assert.AreEqual(math.PI_DBL, flight.Trim);
            var exhaust = new EngineExhaust { Duration = 1.6f };
            var stage = ShipFlight.Of(flight, default);
            exhaust.Advance(Frame, flight.BurnDeltaV, stage.Burning, false);
            exhaust.EndTail(stage.Burning, flight.Trim, false);
            Assert.IsTrue(exhaust.Visible, "The ship still points as it did at cutoff");
            exhaust.EndTail(stage.Burning, flight.Trim, true);
            Assert.IsFalse(exhaust.Visible);
            Assert.Greater(exhaust.Remaining, 0);
        }
    }
}
