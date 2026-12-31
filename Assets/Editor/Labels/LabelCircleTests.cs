using System;
using System.Numerics;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Labels;

namespace SpaceJunkyard.Tests.Labels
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

        // Also a short step, and also while it is still fading in.
        [TestCase(0, 80)]
        [TestCase(0.05f, 80)]
        [TestCase(0, 10)]
        public void WhereNoWayIsFreeItMovesOutOfSight(float shown, float reach)
        {
            const float frame = 1 / 60f;
            var motion = new LabelCircle();
            var last = motion.Follow(0, reach, shown, false, reveal: shown > 0);
            var opacity = motion.Opacity;
            for (var i = 0; i < 30; i++)
            {
                var way = last.X > reach / 2 ? LabelWay.Unseen : LabelWay.Short;
                var next = motion.Follow(MathF.PI / 2, reach, frame, false, way: way);
                if (motion.Opacity > 0 && opacity > 0)
                {
                    Assert.AreEqual(last, next, $"At {opacity}");
                }
                (last, opacity) = (next, motion.Opacity);
            }
            Assert.Less(Vector2.Distance(last, new Vector2(0, reach)), 0.01f);
            Assert.IsFalse(motion.Moving);
        }

        [Test]
        public void TheLongWayGoesRoundTheOtherSide()
        {
            var motion = new LabelCircle();
            motion.Follow(0, 80, 0, false);
            var furthest = 0f;
            for (var i = 0; i < 240; i++)
            {
                // Once it is halfway round, the rest is the short way.
                var way = LabelCircle.Difference(1, motion.Angle) > 0 ? LabelWay.Long : LabelWay.Short;
                var next = motion.Follow(1, 80, 1 / 60f, false, way: way);
                furthest = MathF.Min(furthest, next.Y);
            }
            Assert.Less(furthest, -79);
            Assert.IsFalse(motion.Moving);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void ALabelCanReturnHalfwayThroughItsExit(int hz)
        {
            const float tolerance = 0.0001f;
            var motion = new LabelPresence();
            var frame = 1f / hz;
            var step = LabelPresence.Step(frame);
            motion.Follow(true, 0, snap: true);
            while (motion.Amount > 0.5f)
            {
                var previous = motion.Amount;
                motion.Follow(false, frame);
                Assert.That(motion.Amount, Is.EqualTo(previous - step).Within(tolerance));
            }
            Assert.IsTrue(motion.Moving);
            var halfway = motion.Amount;
            motion.Follow(true, 0);
            Assert.AreEqual(halfway, motion.Amount);
            while (motion.Moving)
            {
                var previous = motion.Amount;
                motion.Follow(true, frame);
                Assert.That(motion.Amount, Is.EqualTo(Math.Min(1, previous + step)).Within(tolerance));
                Assert.AreEqual(motion.Amount, LabelPresence.Size(motion.Amount, false));
                Assert.AreEqual(1, LabelPresence.Size(motion.Amount, true));
            }
            Assert.AreEqual(1, motion.Amount);
        }

        [Test]
        public void TheTailChangesSideOnlyWhileClosed()
        {
            var fold = new LabelFold();
            Assert.AreEqual(1, fold.Follow(false, 0, false));
            Assert.Greater(fold.Follow(true, 0.05f, false), 0);
            Assert.IsFalse(fold.Left);
            Assert.AreEqual(0, fold.Follow(true, 0.08f, false), 0.001f);
            Assert.IsTrue(fold.Left);
            Assert.Less(fold.Follow(true, 0.1f, false), 1, "A long frame cannot unfold the whole tail");
            Assert.AreEqual(1, fold.Follow(true, 0.05f, false));
            Assert.IsFalse(fold.Moving);
        }
    }
}
