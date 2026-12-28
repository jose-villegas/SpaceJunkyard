using NUnit.Framework;
using SpaceJunkyard.Presentation;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests
{
    // Copies of a part stand around a line through the clay near them.
    public class FoldLineTests
    {
        [Test]
        public void EachArmOfAStarHasItsOwnLine([Values(1.6f, 2, 2.3f)] float along)
        {
            for (var arm = 0; arm < 3; arm++)
            {
                var way = Star.Arm(arm);
                var spot = along * way;
                var line = FoldLine.Near(new Star(), spot + FoldLine.Exit(new Star(), spot, math.up()) * math.up());
                Assert.Greater(math.abs(math.dot(line.Way, way)), math.cos(math.radians(13)), $"Arm {arm} points {way}");
                Assert.Less(math.length(math.cross(line.Point, way)), 0.04f, $"Arm {arm}");
            }
        }

        [Test]
        public void OnTheHullItRunsAlongTheShipWithoutAStep()
        {
            var last = CoreLine.Ship.At(new float3(-4, 0, 0)).Point.y;
            Assert.AreEqual(last, CoreLine.Ship.At(new float3(-2.3f, 0, 1)).Point.y, 0.01f, "Before the nose as at the nose");
            for (var x = -4f; x < 4; x += 0.05f)
            {
                var line = CoreLine.Ship.At(new float3(x, 1, 1));
                Assert.AreEqual(FoldLine.Ahead, line.Way);
                Assert.AreEqual(new float2(x, 0), line.Point.xz);
                Assert.Less(ShipSolid.Hull.Distance(new float3(math.clamp(x, -2, 1.8f), line.Point.yz)), 0, "Inside");
                Assert.AreEqual(last, line.Point.y, 0.04f, $"At {x}");
                last = line.Point.y;
            }
        }

        // Three arms that get thinner to their ends.
        private readonly struct Star : IFoldClay
        {
            public float Distance(float3 point)
            {
                var nearest = float.MaxValue;
                for (var i = 0; i < 3; i++)
                {
                    var share = math.saturate(math.dot(point, Arm(i)) / 2.5f);
                    nearest = math.min(nearest, math.distance(point, share * 2.5f * Arm(i)) - math.lerp(0.85f, 0.2f, share));
                }
                return nearest;
            }

            internal static float3 Arm(int index)
            {
                return math.rotate(quaternion.RotateY(index * 2 * math.PI / 3), new float3(-1, 0, 0));
            }
        }
    }
}