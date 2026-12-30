using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Saves;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests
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
            exhaust.Relight(flight);
            Assert.IsTrue(exhaust.Retrograde);
            Assert.AreEqual(1, exhaust.Shape(false).y);
        }
    }
}
