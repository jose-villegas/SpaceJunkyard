using System;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Clay
{
    // A part turns about the centre of mass of its clay. That is worked out, never written into its file.
    public class ClayMassTests
    {
        private const float Cell = 0.05f;

        [Test]
        public void EveryPartFileKnowsTheCentreOfMassOfItsClay()
        {
            foreach (var part in Resources.LoadAll<BakedPart>("Parts"))
            {
                Assert.IsTrue(PartLibrary.TryFind(part.name, out var place), part.name);
                var middle = Count(point => PartTable.Distance(place, point), part.Size);
                Assert.Less(math.distance(middle, part.Mass), 0.005f, $"{part.name}: {part.Mass}, counted {middle}");
                // The hull stands on nothing.
                Assert.AreEqual(part.name != ShipClay.Hull, PartLibrary.TryFindStand(part.name, out var stand), part.name);
                Assert.AreEqual(part.name != ShipClay.Hull ? part.Mass : default, stand.Mass, part.name);
            }
        }

        // Its panels are no clay, so it needs no rule of its own.
        [Test]
        public void AWingTurnsAboutItsFoot()
        {
            Assert.IsTrue(PartLibrary.TryFind("solar.wing", out var wing));
            Assert.IsTrue(PartLibrary.TryFindStand("solar.wing", out var stand));
            Assert.Less(math.length(stand.Mass), 0.01f);
            Assert.Less(PartTable.Distance(wing, stand.Mass), -0.1f);
        }

        // As a player may shape it one day: half a ball, which is no part in any file.
        [Test]
        public void AnyClayCanBeMeasured()
        {
            static float HalfBall(float3 point)
            {
                return math.max(math.length(point) - 0.6f, -point.x);
            }
            Assert.Less(math.distance(new float3(0.6f * 3 / 8, 0, 0), ClayMass.Middle(HalfBall, 0.6f)), 0.003f);
            var points = ClayMass.Spread(HalfBall, 0.6f, out var grain);
            Assert.AreEqual(ClayMass.Points, points.Count);
            Assert.IsTrue(points.TrueForAll(point => HalfBall(point) <= 0));
            Assert.AreEqual(2 * math.PI / 3 * 0.216f, points.Count * grain * grain * grain, 0.02f, "Together they stand for all of it");
        }

        private static float3 Count(Func<float3, float> distance, float3 half)
        {
            var (sum, count) = (float3.zero, 0);
            var cells = (int3)math.ceil(half / Cell);
            for (var x = -cells.x; x < cells.x; x++)
            {
                for (var y = -cells.y; y < cells.y; y++)
                {
                    for (var z = -cells.z; z < cells.z; z++)
                    {
                        var point = Cell * (new float3(x, y, z) + 0.5f);
                        if (distance(point) <= 0)
                        {
                            (sum, count) = (sum + point, count + 1);
                        }
                    }
                }
            }
            return sum / count;
        }
    }
}