using NUnit.Framework;
using SpaceJunkyard.Presentation.UI.Messages;

namespace SpaceJunkyard.Tests.UI.Messages
{
    // What tips add of their own is in TipRulesTests.
    public class MessageTimeTests
    {
        private const string Words = "Ten words.";

        [Test]
        public void TheTimeGrowsWithTheWords()
        {
            Assert.AreEqual(3.6, MessageTime.Seconds(MessageLevel.Info, Words, false), 1e-9);
            Assert.AreEqual(7.2, MessageTime.Seconds(MessageLevel.Warning, Words, false), 1e-9, "A warning stays twice as long");
            Assert.AreEqual(7.2, MessageTime.Seconds(MessageLevel.Info, Words, true), 1e-9, "Reading aloud takes twice as long");
            Assert.AreEqual(3.24, MessageTime.Seconds(MessageLevel.Info, "\u98db\u8239", false), 1e-9, "A Chinese sign says as much as two letters");
            Assert.AreEqual(3.24, MessageTime.Seconds(MessageLevel.Info, "\uc6b0\uc8fc", false), 1e-9, "So does a Korean one");
            Assert.AreEqual(3.06, MessageTime.Seconds(MessageLevel.Info, "\U0001F680", false), 1e-9, "A pair of halves is one letter");
            Assert.AreEqual(3.6, MessageTime.Seconds(MessageLevel.Info, "<money>Ten</money> words.", false), 1e-9, "Nobody reads the roles");
        }

        [Test]
        public void AnErrorStaysAsLongAsAWarning()
        {
            var warning = MessageTime.Seconds(MessageLevel.Warning, Words, false);
            Assert.AreEqual(warning, MessageTime.Seconds(MessageLevel.Error, Words, false), 1e-9);
            var time = new MessageTime();
            time.Start(MessageLevel.Error, Words, false);
            Assert.IsFalse(time.Lasts, "Nobody asked it to stay");
            Pass(time, warning - 0.1);
            Assert.IsFalse(time.Over);
            Pass(time, 0.2);
            Assert.IsTrue(time.Over);
        }

        [Test]
        public void OnlyWhatIsAskedToStayIsNeverOverByItself()
        {
            var time = new MessageTime();
            time.Start(MessageLevel.Error, Words, false, true);
            Assert.IsTrue(time.Lasts);
            Pass(time, 600);
            Assert.IsFalse(time.Over);
        }

        [Test]
        public void ItsTimeStandsStillWhileItIsHeld()
        {
            var time = new MessageTime();
            time.Start(MessageLevel.Info, Words, false);
            Pass(time, 3);
            time.Held = true;
            Pass(time, 60);
            Assert.IsFalse(time.Over);
            time.Held = false;
            Pass(time, 0.5);
            Assert.IsFalse(time.Over, "Only the time that was left");
            Pass(time, 0.2);
            Assert.IsTrue(time.Over);
        }

        [Test]
        public void NothingRunsOutInTheBackground()
        {
            // Stays 3.6 seconds.
            var time = new MessageTime();
            time.Start(MessageLevel.Info, Words, false);
            time.Pass(3600);
            Pass(time, 3.3);
            Assert.IsFalse(time.Over, "An hour away counts as a quarter of a second");
            Pass(time, 0.1);
            Assert.IsTrue(time.Over);
        }

        [Test]
        public void TheNextMessageStartsAfresh()
        {
            var time = new MessageTime();
            time.Start(MessageLevel.Error, Words, false, true);
            time.Held = true;
            time.Start(MessageLevel.Info, Words, false);
            Assert.IsFalse(time.Held || time.Lasts || time.Over);
            Pass(time, 4);
            Assert.IsTrue(time.Over);
        }

        // In the short steps of a running game.
        private static void Pass(MessageTime time, double seconds)
        {
            for (; seconds > 0; seconds -= 0.02)
            {
                time.Pass(System.Math.Min(seconds, 0.02));
            }
        }
    }
}
