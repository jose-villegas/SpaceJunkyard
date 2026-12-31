using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using Unity.Mathematics;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // Copies of a part stand around a line through the middle of the hull.
    public class FoldLineTests
    {
        [Test]
        public void OnTheHullItRunsAlongTheShipWithoutAStep()
        {
            var last = CoreLine.Ship.At(new float3(-4, 0, 0)).Point.y;
            Assert.AreEqual(last, CoreLine.Ship.At(new float3(-2.3f, 0, 1)).Point.y, 0.01f, "Before the nose as at the nose");
            for (var x = -4f; x < 4; x += 0.05f)
            {
                var line = CoreLine.Ship.At(new float3(x, 1, 1));
                Assert.AreEqual(FoldLine.Along, line.Way);
                Assert.AreEqual(new float2(x, 0), line.Point.xz);
                Assert.Less(ShipSolid.Hull.Distance(new float3(math.clamp(x, -2, 1.8f), line.Point.yz)), 0, "Inside");
                Assert.AreEqual(last, line.Point.y, 0.04f, $"At {x}");
                last = line.Point.y;
            }
        }
    }
}
