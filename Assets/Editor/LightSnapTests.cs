using NUnit.Framework;
using SpaceJunkyard.Presentation;

namespace SpaceJunkyard.Tests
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
    }
}
