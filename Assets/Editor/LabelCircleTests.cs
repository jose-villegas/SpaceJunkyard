using System;
using System.Numerics;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Labels;

namespace SpaceJunkyard.Tests
{
    public class LabelCircleTests
    {
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void ItTakesTheShortWayAndLimitsTravelAtALongReach(int hz)
        {
            const float distance = 144;
            const float target = -2.7f;
            var motion = new LabelCircle();
            var step = 1f / hz;
            var last = motion.Follow(2.7f, distance, 0, false);
            for (var i = 0; i < hz * 2; i++)
            {
                var next = motion.Follow(target, distance, step, false);
                Assert.AreEqual(distance, next.Length(), 0.001f);
                Assert.LessOrEqual(Vector2.Distance(last, next), 480 * step + 0.01f);
                Assert.Less(next.X, 0, "Stay on the short arc across the angle seam");
                last = next;
            }
            Assert.IsFalse(motion.Moving);
            Assert.Less(Vector2.Distance(last, LabelCircle.Ray(target) * distance), 0.01f);
        }

        [Test]
        public void ALongFrameDoesNotTeleport()
        {
            var motion = new LabelCircle();
            var start = motion.Follow(0, 144, 0, false);
            var end = motion.Follow(MathF.PI, 40, 4, false);
            Assert.LessOrEqual(Vector2.Distance(start, end), 24.01f);
            Assert.IsTrue(motion.Moving);
        }

        [Test]
        public void WithReducedMotionALargeChangeHappensUnseen()
        {
            var motion = new LabelCircle();
            var start = motion.Follow(0, 80, 0, true);
            var end = LabelCircle.Ray(MathF.PI / 2) * 80;
            var last = start;
            var opacity = motion.Opacity;
            for (var i = 0; i < 30; i++)
            {
                var next = motion.Follow(MathF.PI / 2, 80, 1 / 60f, true);
                if (opacity > 0 && motion.Opacity > 0)
                {
                    Assert.AreEqual(last, next);
                }
                (last, opacity) = (next, motion.Opacity);
            }
            Assert.AreEqual(end, last);
            Assert.AreEqual(1, opacity);
            Assert.IsFalse(motion.Moving);
        }

        [Test]
        public void TheTailChangesSideOnlyWhileClosed()
        {
            var fold = new LabelFold();
            Assert.AreEqual(1, fold.Follow(false, 0, false));
            Assert.Greater(fold.Follow(true, 0.04f, false), 0);
            Assert.IsFalse(fold.Left);
            Assert.AreEqual(0, fold.Follow(true, 0.08f, false));
            Assert.IsTrue(fold.Left);
            Assert.AreEqual(1, fold.Follow(true, 0.1f, false));
            Assert.IsFalse(fold.Moving);
        }
    }
}
