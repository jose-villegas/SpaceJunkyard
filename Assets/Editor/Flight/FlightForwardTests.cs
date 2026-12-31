using NUnit.Framework;
using SpaceJunkyard.Presentation.Models;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Flight
{
    public sealed class FlightForwardTests
    {
        private const float Tolerance = 0.0001f;

        [TestCase(0, 0, 1)]
        [TestCase(1, 0, 0)]
        [TestCase(0, 1, 0)]
        public void AShipsOwnForwardFollowsTheHeadingInBothBurns(float x, float y, float z)
        {
            var forward = new float3(x, y, z);
            var authored = quaternion.RotateY(math.PI);
            var frame = ClayShip.AlignForward(authored, forward);
            var heading = quaternion.RotateY(0.7f);
            foreach (var burn in new[] { heading, math.mul(heading, quaternion.RotateY(math.PI)) })
            {
                var expected = math.rotate(burn, math.right());
                var actual = math.rotate(math.mul(burn, frame), forward);
                Assert.That(math.distance(actual, expected), Is.LessThan(Tolerance));
            }
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void NoseFirstAndUnknownDesignsKeepTheAuthoredFrame(float x)
        {
            var authored = quaternion.RotateY(math.PI);
            var frame = ClayShip.AlignForward(authored, new float3(x, 0, 0));
            Assert.That(math.distance(authored.value, frame.value), Is.LessThan(Tolerance));
        }
    }
}
