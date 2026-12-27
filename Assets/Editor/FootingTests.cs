using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // How a wing stands on the clay: its foot on the surface, its mast straight out, and its folded pleats on top.
    public class FootingTests
    {
        [TestCase(-1.3f, -0.14f, 1.5f, 0, 0, 1)]
        [TestCase(-1.3f, -0.2f, -1.1f, 0, 0, -1)]
        [TestCase(0.5f, -1.2f, 0, 0, -1, 0)]
        [TestCase(-0.3f, -0.95f, 0.95f, 0, -0.82f, 0.57f)]
        public void AWingStandsStraightOutFromTheHull(float x, float y, float z, float outX, float outY, float outZ)
        {
            foreach (var turn in new[] { Quaternion.identity, Quaternion.Euler(70, 130, 20) })
            {
                var part = Stand(new Footing(), new Vector3(x, y, z), turn);
                var hinge = ShipLaunchTests.Mast(part).Hinge;
                Assert.AreEqual(0, ShipSolid.Hull.Distance(part.Position), 0.005f, "On the surface");
                Assert.Greater(math.dot(math.rotate(hinge.rot, new float3(0, 0, 1)), new float3(outX, outY, outZ)), 0.999f, "Straight out");
                Assert.IsTrue(outY == -1 || math.rotate(hinge.rot, new float3(0, 1, 0)).y > 0, "The pleats are on top");
            }
        }

        // Under the hull neither way round is better.
        [Test]
        public void UnderTheHullAWingStaysTheWayItWas()
        {
            foreach (var side in new[] { 0, 180 })
            {
                var was = Quaternion.Euler(0, side, 0) * Quaternion.Euler(180, 0, 0);
                Assert.Less(Quaternion.Angle(was, Stand(new Footing(), new Vector3(0.5f, -1.2f, 0), was).Rotation), 1, $"Turned by {side}");
            }
        }

        [Test]
        public void AWingStandsOnOtherPartsToo()
        {
            var beam = ShipLaunchTests.Part("frame.beam", new Vector3(3, -0.15f, 0));
            var part = Stand(new Footing { Clay = ShipClay.Alone(beam).Value }, new Vector3(3.2f, 0.2f, 0), Quaternion.identity);
            Assert.AreEqual(0, ShipClay.Alone(beam).Value.Distance(part.Position), 0.01f);
            Assert.Less(Vector3.Angle(Vector3.up, part.Rotation * Vector3.up), 5);
        }

        private static World.Ships.ShipPart Stand(in Footing footing, Vector3 place, Quaternion turn)
        {
            Assert.IsTrue(PartLibrary.TryFindMast(ShipClay.Wing, out var mast));
            var pose = footing.At(place, turn, mast);
            return ShipLaunchTests.Part(ShipClay.Wing, pose.position, pose.rotation);
        }
    }

    public partial class ShipyardTests
    {
        // Pulled out of the tray and along the ship, a wing turns with the clay under the finger.
        [UnityTest]
        public IEnumerator AWingFromTheTrayStandsOnTheClayUnderTheFinger()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var side = ShipLaunchTests.Wings(new Vector3(-1.3f, -0.14f, 0))[1];
            Drag(_root.Q("solar.wing").worldBound.center, At(side.Position));
            Assert.Less(Vector3.Distance(side.Position, Part(1).Position), 0.1f);
            Assert.Less(Quaternion.Angle(side.Rotation, Part(1).Rotation), 3);

            // Onto the slope of the hull below it.
            var place = new Vector3(-0.3f, -0.9f, -0.92f);
            yield return Settle();
            Drag(At(Part(1).Position), At(place));
            Assert.Less(Vector3.Distance(place, Part(1).Position), 0.15f);
            Assert.AreEqual(0, ShipSolid.Hull.Distance(Part(1).Position), 0.01f, "Never in or off the hull");
            Assert.Less(Vector3.Angle(new Vector3(0, -0.82f, -0.57f), Part(1).Rotation * Vector3.up), 8);
        }
    }
}
