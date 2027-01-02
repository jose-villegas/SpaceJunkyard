using NUnit.Framework;
using SpaceJunkyard.Presentation.Labels;

namespace SpaceJunkyard.Tests.Labels
{
    public class LabelGrowthTests
    {
        private const float Frame = 0.01f;
        private LabelGrowth _growth;

        [SetUp]
        public void SetUp()
        {
            _growth = default;
            _growth.Follow(LabelGrowth.Nothing, Frame);
        }

        [Test]
        public void ItWaitsAndThenTheDotTheLineTheBeadAndTheWordsCome()
        {
            Play(1, LabelGrowth.Delay - 0.02f);
            Assert.AreEqual((true, LabelGrowth.Nothing), (_growth.Coming, _growth.Shown));
            Play(1, 0.04f);
            Assert.AreEqual(1, _growth.Shown);
            for (var last = 0f; _growth.Moving; last = _growth.Amount)
            {
                _growth.Follow(1, Frame);
                var amount = _growth.Amount;
                Assert.Greater(amount, last);
                Assert.IsTrue(LabelGrowth.Dot(amount) >= LabelGrowth.Line(amount) && LabelGrowth.Line(amount) >= LabelGrowth.Bead(amount) &&
                    LabelGrowth.Bead(amount) >= LabelGrowth.Words(amount), $"In their order at {amount}");
            }
            Assert.AreEqual((1f, 1f, 1f, 1f), (LabelGrowth.Dot(1), LabelGrowth.Line(1), LabelGrowth.Bead(1), LabelGrowth.Words(1)));
        }

        [Test]
        public void AnotherOneComesOnceTheLastIsGone()
        {
            Play(1, 1);
            var last = _growth.Amount;
            while (_growth.Shown == 1)
            {
                _growth.Follow(2, Frame);
                Assert.Less(_growth.Amount, last);
                last = _growth.Amount;
            }
            Play(2, 1);
            Assert.AreEqual((2, 1f, false), (_growth.Shown, _growth.Amount, _growth.Moving));
        }

        [Test]
        public void HalfwayItGoesOnFromWhatIsSeen()
        {
            Play(1, 1);
            Play(LabelGrowth.Nothing, 0.05f);
            var amount = _growth.Amount;
            Assert.That(amount, Is.InRange(0.1f, 0.9f));
            _growth.Follow(1, Frame);
            Assert.That(_growth.Amount, Is.InRange(amount, amount + 0.1f), "Without waiting again");
        }

        [Test]
        public void OneThatWasGoneBeginsAnewThoughItsLabelIsStillLeaving()
        {
            Play(1, 1);
            _growth.Retire();
            Play(LabelGrowth.Nothing, 0.05f);
            for (var (time, last) = (Frame, _growth.Amount); time < LabelGrowth.Delay - Frame / 2; time += Frame, last = _growth.Amount)
            {
                _growth.Follow(1, Frame);
                Assert.IsTrue(_growth.Shown != 1 && (_growth.Amount < last || last == 0), $"After {time} s");
            }
            Play(1, 0.5f);
            Assert.AreEqual((1, 1f, false), (_growth.Shown, _growth.Amount, _growth.Moving));
        }

        [Test]
        public void QuickTapsInARowShowNothing()
        {
            for (var tap = 0; tap < 20; tap++)
            {
                Play(1 + tap % 2, 0.1f);
                Assert.AreEqual(LabelGrowth.Nothing, _growth.Shown);
            }
        }

        [Test]
        public void WhatIsThereAsTheScreenOpensHasItsLabelAtOnce()
        {
            _growth = default;
            _growth.Follow(3, Frame);
            Assert.AreEqual((3, 1f, false), (_growth.Shown, _growth.Amount, _growth.Moving));
            _growth.Renumber(3, 5);
            _growth.Follow(5, Frame);
            Assert.AreEqual((5, 1f, false), (_growth.Shown, _growth.Amount, _growth.Moving), "The same part under another number");
        }

        private void Play(int subject, float seconds)
        {
            for (var time = 0f; time < seconds - Frame / 2; time += Frame)
            {
                _growth.Follow(subject, Frame);
            }
        }
    }
}
