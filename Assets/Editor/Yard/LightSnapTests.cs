using NUnit.Framework;
using SpaceJunkyard.Presentation.Yard;

namespace SpaceJunkyard.Tests.Yard
{
    public class LightSnapTests
    {
        [TestCase(0.25f, 0.04f)]
        [TestCase(0.25f, 0.016f)]
        [TestCase(15, 3)]
        public void StepsAreEasyToHitAndNothingIsOutOfReach(float step, float rest)
        {
            for (var i = -400; i <= 400; i++)
            {
                var value = i * step / 97;
                Assert.AreEqual(value, LightSnap.Settle(LightSnap.Release(value, step, rest), step, rest), step * 1e-3f,
                    "Nothing moves before the pull does");
            }
            foreach (var even in new[] { -2 * step, 0, step })
            {
                Assert.AreEqual(even, LightSnap.Settle(even + 0.95f * rest, step, rest), 1e-5f);
                Assert.AreEqual(even, LightSnap.Settle(even - 0.95f * rest, step, rest), 1e-5f);
            }
            var last = float.MinValue;
            for (var pulled = -3 * step; pulled < 3 * step; pulled += step / 500)
            {
                var next = LightSnap.Settle(pulled, step, rest);
                Assert.GreaterOrEqual(next, last - 1e-4f * step, "Never backwards");
                Assert.IsTrue(last == float.MinValue || next - last < step / 100, "Never a jump");
                Assert.LessOrEqual(System.Math.Abs(next - pulled), rest * 1.001f, "Close to the finger");
                last = next;
            }
        }

        // A whole pull, from wherever the value was. Two rests is as far as the result can be from the finger.
        [TestCase(0.25f, 0.04f)]
        [TestCase(15, 3)]
        public void APullFromAnywhereEndsWithinTwoRestsOfTheFinger(float step, float rest)
        {
            var worst = 0f;
            for (var i = -300; i <= 300; i++)
            {
                var start = i * step / 123.7f;
                var from = LightSnap.Release(start, step, rest);
                for (var pull = -2 * step; pull <= 2 * step; pull += step / 97)
                {
                    var off = System.Math.Abs(LightSnap.Settle(from + pull, step, rest) - (start + pull));
                    Assert.LessOrEqual(off, 2 * rest * 1.001f, $"From {start}, pulled {pull}");
                    worst = System.Math.Max(worst, off);
                }
            }
            Assert.Greater(worst, 1.9f * rest, "The bound is the real one");
        }
    }
}
