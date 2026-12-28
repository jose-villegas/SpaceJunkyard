using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Where the sign of a part goes that may not stay where it is, and the dashes around that part.
    public sealed class PlaceSignTests
    {
        private static readonly Rect Bench = new(0, 0, 400, 300);
        private static readonly Vector2 Away = new(-999, 0);

        [Test]
        public void TheSignStandsAboveThePart()
        {
            var spot = new SignSpot();
            var part = new Rect(180, 130, 60, 40);
            Assert.AreEqual(new Vector2(210, 107), spot.Follow(part, Bench, Rect.zero, new Vector2(210, 150)));
        }

        [Test]
        public void ItKeepsClearOfTheFingerTheEdgesAndTheButtons()
        {
            var part = new Rect(180, 130, 60, 40);
            var left = new Vector2(157, 150);
            Assert.AreEqual(left, new SignSpot().Follow(part, Bench, Rect.zero, new Vector2(210, 140)), "Finger");
            Assert.AreEqual(left, new SignSpot().Follow(part, new Rect(0, 90, 400, 200), Rect.zero, Away), "Edge");
            Assert.AreEqual(left, new SignSpot().Follow(part, Bench, new Rect(190, 95, 40, 10), Away), "Buttons");
        }

        [Test]
        public void ItKeepsItsSideWhileThatHasRoom()
        {
            var spot = new SignSpot();
            var left = spot.Follow(new Rect(180, 20, 60, 40), Bench, Rect.zero, Away);
            Assert.AreEqual(157, left.x);
            Assert.AreEqual(157, spot.Follow(new Rect(180, 130, 60, 40), Bench, Rect.zero, Away).x, "Above has room again");
            Assert.AreEqual(107, spot.Follow(new Rect(10, 130, 60, 40), Bench, Rect.zero, Away).y, "The left has none now");
        }

        [Test]
        public void WithoutRoomAnywhereItStaysOnTheBench()
        {
            var spot = new SignSpot().Follow(new Rect(-50, -50, 600, 500), Bench, Rect.zero, Away);
            Assert.AreEqual(new Vector2(250, 21), spot);
        }

        [Test]
        public void TheLineGoesAroundTheCorners()
        {
            var reach = new float[64];
            for (var i = 0; i < reach.Length; i++)
            {
                var angle = 2 * Mathf.PI * i / reach.Length;
                reach[i] = 30 * Mathf.Abs(Mathf.Cos(angle)) + 10 * Mathf.Abs(Mathf.Sin(angle));
            }
            var corners = new List<Vector2>();
            DashedLine.Around(reach, corners);
            foreach (var corner in corners)
            {
                Assert.AreEqual(30, Mathf.Abs(corner.x), 0.01f);
                Assert.AreEqual(10, Mathf.Abs(corner.y), 0.01f);
            }
        }

        [Test]
        public void DashesMeetInStepAndGoAroundCorners()
        {
            var ring = new[] { new Vector2(0, 0), new Vector2(50, 0), new Vector2(50, 23), new Vector2(0, 23) };
            var points = new List<Vector2>();
            var ends = new List<int>();
            DashedLine.Cut(ring, 7, 5, points, ends);
            Assert.AreEqual(12, ends.Count);
            Assert.AreEqual(points.Count, ends[^1]);
            for (int dash = 0, from = 0; dash < ends.Count; from = ends[dash++])
            {
                var length = 0f;
                for (var i = from + 1; i < ends[dash]; i++)
                {
                    length += Vector2.Distance(points[i - 1], points[i]);
                }
                Assert.AreEqual(7 * 146 / 144f, length, 0.01f, $"Dash {dash}");
            }
            Assert.AreEqual(5 * 146 / 144f, Vector2.Distance(points[^1], ring[0]), 0.01f);
        }
    }
}
