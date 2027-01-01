using NUnit.Framework;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;

namespace SpaceJunkyard.Tests.UI.Skin
{
    // The edge of clay with a tab as plain numbers. How its light looks is left to pictures.
    public class FaceShapeTests
    {
        private const float Corner = PanelSlide.Corner;
        private const float Step = 0.5f;

        // Once all around it, at every height that a slide can stop at: never a turn sharper than the corner of the panel, so no kink and no step.
        [TestCase(206, 48)]
        [TestCase(276, 48)]
        [TestCase(236, 130)]
        public void TheEdgeIsOneCurveAtEveryHeight(float width, float height)
        {
            for (var rise = 0f; rise <= PanelSlide.Tab; rise += 0.25f)
            {
                Walk(new Vector2(width, height), rise);
            }
        }

        [Test]
        public void ANarrowTabStaysLowEnoughForItsCurves()
        {
            // Without a tab it is a plain face, which is laid without this.
            Assert.AreEqual(0, FaceShape.Highest(Corner, Corner));
            var before = 0f;
            for (var width = PanelSlide.TabStart + Corner; width <= 110; width += 0.25f)
            {
                var rise = FaceShape.Highest(width - PanelSlide.TabStart, Corner);
                Assert.GreaterOrEqual(rise, before, $"{width}");
                Walk(new Vector2(width, 48), rise);
                before = rise;
            }
            Assert.AreEqual(PanelSlide.Tab, before);
        }

        // The plain colour, before there is a picture, has its curves between the same lines: each touches the edge where both curves meet.
        [Test]
        public void ThePlainOutlineRunsAlongTheSameEdge()
        {
            var body = new Vector2(236, 48);
            for (var rise = 0.25f; rise <= PanelSlide.Tab; rise += 0.25f)
            {
                var shape = new FaceShape(PanelSlide.TabStart, rise);
                var line = new Vector2(2 * shape.Cross(Corner), rise);
                var middle = new Vector2(PanelSlide.TabStart, body.y + rise / 2);
                Assert.AreEqual(0, shape.Edge(body, Corner, middle, out var way), 0.001f, $"{rise}");
                Assert.AreEqual(0, Vector2.Dot(way, line.normalized), 0.001f, $"{rise}: another slope");
                Assert.GreaterOrEqual(line.x, -0.001f, $"{rise}: it leans over");
            }
        }

        // The approved places: the curves of the whole tab have their middles at 26, 70 and at 70, 72.
        [Test]
        public void TheWholeTabHasItsCurvesWhereTheyWereDrawn()
        {
            var shape = new FaceShape(PanelSlide.TabStart, PanelSlide.Tab);
            for (var turn = 5; turn < 90; turn += 5)
            {
                var (across, up) = (Mathf.Sin(turn * Mathf.Deg2Rad), Mathf.Cos(turn * Mathf.Deg2Rad));
                Check(new Vector2(26, 70) + Corner * new Vector2(across, -up), new Vector2(-across, up));
                Check(new Vector2(70, 72) + Corner * new Vector2(-across, up), new Vector2(-across, up));
            }

            void Check(Vector2 at, Vector2 outward)
            {
                Assert.AreEqual(0, shape.Edge(new Vector2(236, 48), Corner, at, out var way), 0.001f, $"{at}");
                Assert.Less(Vector2.Distance(outward, way), 0.001f, $"{at}");
                Assert.AreEqual(1, shape.Edge(new Vector2(236, 48), Corner, at + outward, out _), 0.001f, $"Outside {at}");
                Assert.AreEqual(-1, shape.Edge(new Vector2(236, 48), Corner, at - outward, out _), 0.001f, $"Inside {at}");
            }
        }

        // From the middle of its lower edge to the right, until it is there again.
        private static void Walk(Vector2 body, float rise)
        {
            var shape = new FaceShape(PanelSlide.TabStart, rise);
            var start = new Vector2(body.x / 2, 0);
            var (at, way) = (start, Vector2.down);
            var (sharpest, off, turned, reached) = (0f, 0f, 0f, Vector2.zero);
            var steps = 0;
            do
            {
                var next = at + Step * new Vector2(-way.y, way.x);
                next -= shape.Edge(body, Corner, next, out var outward) * outward;
                off = Mathf.Max(off, Mathf.Abs(shape.Edge(body, Corner, next, out outward)));
                var turn = Vector2.SignedAngle(way, outward);
                (sharpest, turned) = (Mathf.Max(sharpest, Mathf.Abs(turn)), turned + turn);
                (at, way, reached) = (next, outward, Vector2.Max(reached, next));
            }
            while (++steps < 5000 && (turned < 350 || Vector2.Distance(at, start) > Step));
            var where = $"{body}, a tab of {rise}";
            Assert.Less(steps, 5000, $"{where}: it never closes");
            Assert.Less(off, 0.01f, $"{where}: a step in the edge");
            Assert.Less(sharpest, 1.1f * Step / Corner * Mathf.Rad2Deg, $"{where}: a kink");
            Assert.AreEqual(360, turned, 0.5f, where);
            Assert.Less(Vector2.Distance(new Vector2(body.x, body.y + rise), reached), 0.02f, $"{where}: it reaches {reached}");
        }
    }
}
