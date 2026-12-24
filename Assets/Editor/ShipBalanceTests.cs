using System;
using NUnit.Framework;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace SpaceJunkyard.Tests
{
    public class ShipBalanceTests
    {
        private static readonly double3 Nose = new(-1, 0, 0);

        [Test]
        public void MochiFliesNoseFirstWithBothBoostersAtFull()
        {
            AssertBalance(ShipBlueprintTests.Mochi(), Nose, 2, 1, 1);
            AssertBalance(ShipBlueprintTests.Mochi("hold.large"), Nose, 2, 1, 1);
            var specs = ShipBlueprintTests.Derive(ShipBlueprintTests.Mochi());
            Assert.AreEqual(specs.BurnSeconds, Of(ShipBlueprintTests.Mochi(), out _).BurnSeconds, "As long as today");
        }

        [Test]
        public void EnginesThatPushAsideOnlyCountForwardAndAnAwkwardOneStaysOff()
        {
            // The push to either side cancels.
            AssertBalance(Turned(30, -30), Nose, 2 * math.cos(math.PI_DBL / 6), 1, 1);
            // Tail first.
            AssertBalance(Turned(180, 180), -Nose, 2, 1, 1);
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(-1.35f, -1.9f, 0), Quaternion.Euler(0, 0, -90)));
            AssertBalance(ship, Nose, 2, 1, 1, 0);
        }

        [Test]
        public void NothingBalancedIsNoPush()
        {
            AssertBalance(Turned(0, 180), 0, 0, 0, 0);
            // One booster, far beside the centre of mass.
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAt(2);
            AssertBalance(ship, 0, 0, 0);
            ship.Parts.RemoveAll(part => part.Id == "drive.booster");
            AssertBalance(ship, 0, 0);
        }

        // The largest push there is, from SciPy's linear program for the same engines. Every third pushes a little aside,
        // every fourth has half the push. Rounding may cost half a hundredth, but never the balance.
        [TestCase(1u, 3, 0)]
        [TestCase(2u, 4, 0)]
        [TestCase(3u, 6, 1.5743)]
        [TestCase(4u, 6, 3.5272)]
        [TestCase(5u, 9, 5.4013)]
        [TestCase(6u, 12, 4.424)]
        [TestCase(7u, 40, 29.5874)]
        [TestCase(8u, 127, 99.5793)]
        public void ScatteredEnginesPushAsHardAsTheyCanInBalance(uint seed, int count, double exact)
        {
            var engines = Scattered(seed, count);
            var throttles = new double[count];
            var centre = new double3(0.2, -0.1, 0.1);
            var push = Throttles.Solve(engines, centre, Nose, throttles);
            Assert.That(push, Is.InRange(0.995 * exact - 1e-3, exact + 1e-3));
            AssertBalanced(engines, throttles, centre, Nose, push);
        }

        [Test]
        public void TwoWeakEnginesHoldAStrongOne()
        {
            var engines = new[]
            {
                new Engine { Place = new double3(1, 0, 2), Push = Nose },
                new Engine { Place = new double3(1, 0, -2), Push = Nose / 2 },
                new Engine { Place = new double3(1, 0, -2), Push = Nose / 2 }
            };
            var throttles = new double[3];
            Assert.AreEqual(2, Throttles.Solve(engines, 0, Nose, throttles), 1e-3);
            // Without one of them the strong one has to give way.
            Assert.Less(Throttles.Solve(engines.AsSpan(0, 2), 0, Nose, throttles), 1.3);
            Assert.Less(throttles[0], 0.8);
            Assert.AreEqual(1, throttles[1], 1e-3);
        }

        [Test]
        public void AMirroredShipFliesTheMirroredWay()
        {
            var ship = Turned(15, 0);
            var mirrored = Turned(0, -15);
            var one = Of(ship, out var throttles);
            var other = Of(mirrored, out var swapped);
            Assert.AreEqual(one.Push, other.Push, 1e-3);
            AssertNear(one.Forward * new double3(1, 1, -1), other.Forward);
            Assert.Greater(math.abs(one.Forward.z), 0.05, "Askew, or there is nothing to mirror");
            Assert.AreEqual(throttles[0], swapped[1], 1e-3);
            Assert.AreEqual(throttles[1], swapped[0], 1e-3);
        }

        [Test]
        public void TheFullestShipIsBalancedWithoutGarbageAndAlwaysTheSameWay()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            var random = new Unity.Mathematics.Random(9);
            while (ship.Parts.Count < ShipBlueprint.MaxParts)
            {
                var place = random.NextFloat3(-ShipBlueprint.Reach, ShipBlueprint.Reach);
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", place, Quaternion.Euler(0, 15 * random.NextInt(-2, 3), 0)));
            }
            var catalog = ShipBlueprintTests.Catalog();
            var throttles = new double[ShipBlueprint.MaxParts];
            Assert.AreEqual(127, ShipBalance.Of(ship, catalog, throttles, out var first));
            Assert.Greater(first.Push, 60);
            var again = new double[ShipBlueprint.MaxParts];
            var second = default(ShipBalance);
            Assert.That(() => { ShipBalance.Of(ship, catalog, again, out second); }, Is.Not.AllocatingGCMemory());
            Assert.AreEqual((first.Forward, first.Push, first.BurnSeconds), (second.Forward, second.Push, second.BurnSeconds));
            CollectionAssert.AreEqual(throttles, again);
        }

        // Mochi with its boosters turned about the upright axis, in degrees.
        private static ShipBlueprint Turned(float right, float left)
        {
            var ship = ShipBlueprintTests.Mochi();
            var boosters = ship.Parts.FindAll(part => part.Id == "drive.booster");
            boosters[0].Rotation = Quaternion.Euler(0, right, 0);
            boosters[1].Rotation = Quaternion.Euler(0, left, 0);
            return ship;
        }

        private static Engine[] Scattered(uint seed, int count)
        {
            var random = new Unity.Mathematics.Random(seed);
            var engines = new Engine[count];
            for (var i = 0; i < count; i++)
            {
                var place = random.NextDouble3(new double3(-5.6, -2, -5.5), new double3(5.6, 2, 5.5));
                var push = i % 3 > 0 ? Nose : math.normalize(new double3(-1, random.NextDouble2(-1, 1)));
                engines[i] = new Engine { Place = place, Push = push * (i % 4 == 3 ? 0.5 : 1) };
            }
            return engines;
        }

        private static ShipBalance Of(ShipBlueprint ship, out double[] throttles)
        {
            var room = new double[ShipBlueprint.MaxParts];
            var count = ShipBalance.Of(ship, ShipBlueprintTests.Catalog(), room, out var balance);
            throttles = room[..count];
            return balance;
        }

        private static void AssertBalance(ShipBlueprint ship, double3 forward, double push, params double[] throttles)
        {
            var balance = Of(ship, out var actual);
            AssertNear(forward, balance.Forward);
            Assert.AreEqual(push, balance.Push, 2e-3);
            Assert.AreEqual(push > 0, balance.Flies);
            Assert.AreEqual(push > 0 ? 16 / push : 0, balance.BurnSeconds, 0.02);
            Assert.That(actual, NUnit.Framework.Is.EqualTo(throttles).Within(2e-3));
        }

        private static void AssertBalanced(Engine[] engines, double[] throttles, double3 centre, double3 forward, double push)
        {
            double3 sum = 0;
            double3 turn = 0;
            for (var i = 0; i < engines.Length; i++)
            {
                Assert.That(throttles[i], Is.InRange(0, 1));
                sum += throttles[i] * engines[i].Push;
                turn += throttles[i] * math.cross(engines[i].Place - centre, engines[i].Push);
            }
            AssertNear(push * forward, sum);
            Assert.LessOrEqual(math.cmax(math.abs(turn)), Throttles.Miss * push + 2e-3);
        }

        private static void AssertNear(double3 expected, double3 actual)
        {
            Assert.Less(math.cmax(math.abs(expected - actual)), 2e-3, $"{expected} against {actual}");
        }
    }
}
