using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.App
{
    public class PatienceTests
    {
        [Test]
        public void WhileFramesComeOnlyTheSecondsCount([Values(1, 5, 15, 120)] int seconds, [Values(20, 60, 200)] int rate)
        {
            var patience = new Patience(seconds, 100, 7);
            for (var frame = 1; frame < seconds * rate; frame++)
            {
                Assert.IsFalse(patience.IsOver(100 + (frame - 0.5f) / rate, 7 + frame), $"Frame {frame}");
            }
            Assert.IsTrue(patience.IsOver(100 + seconds, 7 + seconds * rate));
        }

        [Test]
        public void ABusyPcGetsTheFramesOfASlowOne()
        {
            var patience = new Patience(15, 100, 7);
            for (var frame = 1; frame < 300; frame++)
            {
                Assert.IsFalse(patience.IsOver(100 + 2 * frame, 7 + frame), $"Frame {frame}");
            }
            Assert.IsTrue(patience.IsOver(700, 307), "A state that never comes still fails");
        }

        [Test]
        public void ItIsOverOnceNoFrameComes()
        {
            var patience = new Patience(5, 100, 7);
            Assert.IsFalse(patience.IsOver(99 + TestClock.Hang, 7));
            Assert.IsFalse(patience.IsOver(101 + TestClock.Hang, 8), "One came after all");
            Assert.IsFalse(patience.IsOver(100 + 2 * TestClock.Hang, 8));
            Assert.IsTrue(patience.IsOver(102 + 2 * TestClock.Hang, 8));
        }

        [UnityTest]
        public IEnumerator AStateThatNeverComesFailsAndSaysWhere()
        {
            yield return new EnterPlayMode();
            var (began, first) = (Time.realtimeSinceStartup, Time.frameCount);
            var wait = Patience.Until(0.5f, () => false, "Some/Where.cs", 12);
            var failed = "";
            while (failed == "")
            {
                try
                {
                    Assert.IsTrue(wait.MoveNext(), "It cannot arrive");
                }
                catch (TimeoutException late)
                {
                    failed = late.Message;
                }
                if (failed == "")
                {
                    yield return null;
                }
            }
            StringAssert.Contains("at Where.cs:12", failed);
            Assert.GreaterOrEqual(Time.realtimeSinceStartup - began, 0.5f);
            Assert.GreaterOrEqual(Time.frameCount - first, 10);
            yield return new ExitPlayMode();
        }

        [Test]
        public void EveryTestHasTheLimitOfTheAssembly()
        {
            Assert.AreEqual(TestLimitAttribute.Seconds * 1000, TestContext.CurrentTestExecutionContext.TestCaseTimeout);
            Assert.Less(TestClock.Hang, TestLimitAttribute.Seconds, "A wait can still say itself that no frame came");
        }
    }
}
