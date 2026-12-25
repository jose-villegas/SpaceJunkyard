using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;

namespace SpaceJunkyard.Tests
{
    // The time is passed in, so a minute of play takes no time here. The store is the one every test gets of its own.
    public class TipRulesTests
    {
        private const string Reset = "reset";
        private const string Zoom = "zoom";
        private const string Saved = "saved";
        private const string Choose = "choose";
        private const string Blocked = "blocked";
        private const string Words = "Ten words.";

        private static readonly TipEntry[] Tips =
        {
            new(Reset, MessageLevel.Info), new(Zoom, MessageLevel.Info), new(Saved, MessageLevel.Warning, true),
            new(Choose, MessageLevel.Error), new(Blocked, MessageLevel.Error)
        };

        private readonly List<(string Id, MessageEnd Why)> _left = new();
        private TipRules _rules;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            _now = 0;
            Restart();
        }

        [Test]
        public void TheTimeGrowsWithTheWords()
        {
            Assert.AreEqual(3.6, MessageTime.Seconds(MessageLevel.Info, Words, false), 1e-9);
            Assert.AreEqual(7.2, MessageTime.Seconds(MessageLevel.Warning, Words, false), 1e-9, "A warning stays twice as long");
            Assert.AreEqual(7.2, MessageTime.Seconds(MessageLevel.Info, Words, true), 1e-9, "Reading aloud takes twice as long");
            Assert.AreEqual(3.24, MessageTime.Seconds(MessageLevel.Info, "\u98db\u8239", false), 1e-9, "A Chinese sign says as much as two letters");
            Assert.AreEqual(3.24, MessageTime.Seconds(MessageLevel.Info, "\uc6b0\uc8fc", false), 1e-9, "So does a Korean one");
            Assert.AreEqual(3.06, MessageTime.Seconds(MessageLevel.Info, "\U0001F680", false), 1e-9, "A pair of halves is one letter");
        }

        [Test]
        public void InfoAndWarningLeaveByThemselves()
        {
            Come(Reset);
            Wait(3.5);
            Assert.AreEqual(Reset, _rules.Current);
            Assert.IsFalse(_rules.Lasts);
            Wait(0.2);
            AssertLeft(Reset, MessageEnd.Over);
            Wait(TipRules.Rest);
            Come(Saved);
            Wait(7);
            Assert.AreEqual(Saved, _rules.Current, "A warning stays longer");
            Wait(0.3);
            AssertLeft(Saved, MessageEnd.Over);
        }

        [Test]
        public void AnErrorStaysUntilItsReasonIsGone()
        {
            Come(Choose);
            Assert.IsTrue(_rules.Lasts);
            Wait(3600);
            Assert.AreEqual(Choose, _rules.Current);
            _rules.Solve(Blocked);
            Assert.AreEqual(Choose, _rules.Current, "Another reason went");
            _rules.Solve(Choose);
            AssertLeft(Choose, MessageEnd.Solved);
            Come(Choose);
        }

        [Test]
        public void ItsTimeStandsStillWhileThePointerIsOnIt()
        {
            Come(Reset);
            Wait(3);
            _rules.Held = true;
            Wait(60);
            Assert.AreEqual(Reset, _rules.Current);
            _rules.Held = false;
            Wait(0.5);
            Assert.AreEqual(Reset, _rules.Current, "Only the time that was left");
            Wait(0.2);
            AssertLeft(Reset, MessageEnd.Over);
        }

        [Test]
        public void TipsRestBetweenEachOther()
        {
            Come(Reset);
            Assert.IsFalse(_rules.Happen(Zoom), "One at a time");
            Wait(3.75);
            Assert.IsNull(_rules.Current, "Nothing waits in line");
            Wait(TipRules.Rest - 0.1);
            Assert.IsFalse(_rules.Happen(Zoom));
            Wait(0.2);
            Come(Zoom);
        }

        [Test]
        public void NoTipComesDuringADragButAnErrorDoes()
        {
            _rules.Dragging = true;
            Assert.IsFalse(_rules.Happen(Reset));
            Come(Choose);
            _rules.Solve(Choose);
            Wait(TipRules.Rest);
            _rules.Dragging = false;
            Come(Reset);
        }

        [Test]
        public void ATipComesOncePerGameStartAndThreeTimesEver()
        {
            for (var start = 0; start < TipRules.MostShowings; start++)
            {
                Come(Reset);
                Wait(60);
                Assert.IsFalse(_rules.Happen(Reset), $"Twice in game start {start}");
                Restart();
            }
            Assert.IsFalse(_rules.Happen(Reset), "A fourth time");
            Come(Zoom);
        }

        [Test]
        public void ATipThatSaysItAllComesOnceEver()
        {
            Come(Saved);
            Restart();
            Assert.IsFalse(_rules.Happen(Saved));
        }

        [Test]
        public void ErrorsHaveNoLimits()
        {
            for (var i = 0; i < 2 * TipRules.MostShowings; i++)
            {
                Come(Choose);
                _rules.Solve(Choose);
            }
        }

        [TestCase(Reset)]
        [TestCase(Saved)]
        [TestCase(Choose)]
        public void WhatThePlayerHasDoneNeverComesAgain(string id)
        {
            Come(id);
            _rules.MarkDone(id);
            AssertLeft(id, MessageEnd.Done);
            Wait(60);
            Assert.IsFalse(_rules.Happen(id));
            Restart();
            Assert.IsFalse(_rules.Happen(id), "In the next game");
        }

        [Test]
        public void WhatThePlayerKnowsIsNeverShown()
        {
            _rules.MarkDone(Reset);
            Assert.IsEmpty(_left);
            Assert.IsFalse(_rules.Happen(Reset));
            Restart();
            Assert.IsFalse(_rules.Happen(Reset), "In the next game");
        }

        [Test]
        public void SentAwayIsNotDone()
        {
            Come(Reset);
            _rules.SendAway();
            AssertLeft(Reset, MessageEnd.SentAway);
            Restart();
            Come(Reset);
        }

        [Test]
        public void AnErrorSentAwayComesWhenThePlayerRunsIntoItAgain()
        {
            Come(Choose);
            _rules.SendAway();
            Assert.IsFalse(_rules.Happen(Choose), "At once");
            Wait(TipRules.Rest - 0.1);
            Assert.IsFalse(_rules.Happen(Choose), "Too early");
            Wait(0.2);
            Assert.IsNull(_rules.Due, "Not by itself");
            Come(Choose);
        }

        [Test]
        public void ANewerErrorTakesThePlaceOfATipWhichThenDoesNotCount()
        {
            Come(Reset);
            Come(Choose);
            Assert.AreEqual((Reset, MessageEnd.Replaced), _left[0]);
            Come(Blocked);
            Assert.AreEqual((Choose, MessageEnd.Replaced), _left[1]);
            _rules.Solve(Blocked);
            Assert.IsNull(_rules.Due, "The first error does not wait in line");
            Wait(TipRules.Rest);
            for (var start = 0; start < TipRules.MostShowings; start++)
            {
                Come(Reset);
                Restart();
            }
            Assert.IsFalse(_rules.Happen(Reset));
        }

        [Test]
        public void ATipWithoutAPlaceDoesNotCount()
        {
            for (var i = 0; i < 2 * TipRules.MostShowings; i++)
            {
                Assert.IsTrue(_rules.Happen(Reset));
            }
            Come(Reset);
        }

        [Test]
        public void AnErrorWithoutAPlaceWaitsForOne()
        {
            Come(Reset);
            Assert.IsTrue(_rules.Happen(Choose));
            Assert.AreEqual((Reset, Choose), (_rules.Current, _rules.Due), "The tip stays until the error has its place");
            Wait(60);
            Assert.IsFalse(_rules.Happen(Zoom), "An error goes first");
            _rules.Show(Choose, Words);
            Assert.AreEqual(Choose, _rules.Current);
            Assert.IsNull(_rules.Due);
        }

        [Test]
        public void AnErrorWhoseReasonWentNoLongerWaits()
        {
            _rules.Happen(Choose);
            _rules.Solve(Choose);
            Assert.IsNull(_rules.Due);
            _rules.Happen(Choose);
            _rules.MarkDone(Choose);
            Assert.IsNull(_rules.Due);
        }

        [Test]
        public void UnderAMenuOnlyAnErrorComesBack()
        {
            Come(Reset);
            _rules.Covered = true;
            AssertLeft(Reset, MessageEnd.Aside);
            Assert.IsFalse(_rules.Happen(Zoom));
            _rules.Covered = false;
            Assert.IsNull(_rules.Due);

            Come(Choose);
            _rules.Covered = true;
            AssertLeft(Choose, MessageEnd.Aside);
            Assert.IsNull(_rules.Due, "Not while the menu is open");
            _rules.Covered = false;
            Assert.AreEqual(Choose, _rules.Due);
            _rules.Covered = true;
            _rules.Solve(Choose);
            _rules.Covered = false;
            Assert.IsNull(_rules.Due, "Its reason went under the menu");
        }

        [Test]
        public void ATipWithoutRoomAnyMoreStepsAside()
        {
            Come(Choose);
            _rules.StepAside();
            AssertLeft(Choose, MessageEnd.Aside);
            Assert.AreEqual(Choose, _rules.Due);
        }

        [Test]
        public void WithAPartInTheHandATipHidesAndComesBackForTheRest()
        {
            Come(Reset);
            Wait(3);
            _rules.PartInHand = true;
            Wait(60);
            Assert.AreEqual((Reset, false), (_rules.Current, _rules.Visible));
            Assert.IsFalse(_rules.Happen(Choose), "Not even an error comes");
            Assert.IsNull(_rules.Due);
            _rules.PartInHand = false;
            Assert.IsTrue(_rules.Visible);
            Assert.AreEqual(Choose, _rules.Due, "The error comes once the hand is free");
            Wait(0.7);
            AssertLeft(Reset, MessageEnd.Over);
        }

        [Test]
        public void AnotherScreenForgetsWhatWasWrongOnThisOne()
        {
            Come(Choose);
            (_rules.Dragging, _rules.PartInHand, _rules.Held) = (true, true, true);
            _rules.Covered = true;
            _rules.LeaveScreen();
            Assert.IsNull(_rules.Due);
            Assert.IsFalse(_rules.Dragging || _rules.PartInHand || _rules.Held || _rules.Covered);
            Wait(TipRules.Rest);
            Come(Reset);
            _rules.LeaveScreen();
            AssertLeft(Reset, MessageEnd.Aside);
            Wait(60);
            Come(Reset);
        }

        [TestCase(Reset)]
        [TestCase(Saved)]
        public void ATipThatHadToStepAsideDoesNotCountButTheRestDoes(string id)
        {
            for (var i = 0; i < 2 * TipRules.MostShowings; i++)
            {
                Come(id);
                _rules.Covered = true;
                _rules.Covered = false;
                Assert.IsFalse(_rules.Happen(id), "A menu opened quickly does not bring it back");
                Wait(19.9);
                Assert.IsFalse(_rules.Happen(id), "Still resting");
                Wait(0.2);
            }
            Restart();
            Come(id);
        }

        [Test]
        public void ANewerErrorThatWaitsIsNotReplacedByAnOlderOne()
        {
            Come(Choose);
            Assert.IsTrue(_rules.Happen(Blocked));
            _rules.Covered = true;
            AssertLeft(Choose, MessageEnd.Aside);
            _rules.Covered = false;
            Assert.AreEqual(Blocked, _rules.Due);
        }

        [Test]
        public void TheErrorOnTheScreenDoesNotComeAgain()
        {
            Come(Choose);
            Assert.IsFalse(_rules.Happen(Choose));
            Assert.IsNull(_rules.Due);
            Assert.IsEmpty(_left);
        }

        [Test]
        public void ReadAloudItStaysTwiceAsLong()
        {
            Assert.IsTrue(_rules.Happen(Reset));
            _rules.Show(Reset, Words, true);
            Wait(7);
            Assert.AreEqual(Reset, _rules.Current);
            Wait(0.5);
            AssertLeft(Reset, MessageEnd.Over);
        }

        // Names and values as they stand on the devices of players. Another name would forget what they know.
        [Test]
        public void WhatIsRememberedKeepsItsNamesAndValues()
        {
            Come(Reset);
            Assert.AreEqual(1, Preferences.Store.GetInt("SpaceJunkyard.Tip.reset", 99), "Shown once");
            _rules.MarkDone(Reset);
            Assert.AreEqual(-1, Preferences.Store.GetInt("SpaceJunkyard.Tip.reset", 99), "Done");
            _rules.Choose(false);
            Assert.AreEqual(0, Preferences.Store.GetInt("SpaceJunkyard.Tips", 99), "Switched off");
            _rules.Choose(true);
            Assert.AreEqual(1, Preferences.Store.GetInt("SpaceJunkyard.Tips", 99), "Switched on");
        }

        [Test]
        public void WhatIsRememberedIsSavedAtOnce()
        {
            var store = new SavingStore(Preferences.Store);
            _rules = new TipRules(Tips, store);
            void Check(string moment)
            {
                Assert.Greater(store.Written, 0, $"{moment}: nothing written");
                Assert.AreEqual(0, store.Unsaved, $"{moment}: not saved");
                store.Written = 0;
            }
            Come(Reset);
            Check("Shown");
            _rules.LeaveScreen();
            Check("Taken back");
            _rules.MarkDone(Reset);
            Check("Done");
            _rules.Choose(false);
            Check("Switched off");
            _rules.Choose(true);
            Check("Switched on");
        }

        [Test]
        public void SwitchedOffNothingComes()
        {
            Come(Choose);
            _rules.Choose(false);
            AssertLeft(Choose, MessageEnd.Aside);
            foreach (var tip in Tips)
            {
                Assert.IsFalse(_rules.Happen(tip.Id), tip.Id);
            }
            Assert.IsNull(_rules.Due);
            Restart();
            Assert.IsFalse(_rules.On, "In the next game too");
            Assert.IsFalse(_rules.Happen(Choose));
        }

        [Test]
        public void SwitchedOnAgainAllTipsBeginAnew()
        {
            _rules.MarkDone(Zoom);
            Come(Saved);
            _rules.Choose(true);
            Assert.AreEqual(Saved, _rules.Current, "It was on already");
            _rules.Choose(false);
            _rules.Choose(true);
            Assert.IsFalse(Preferences.Store.Has(TipRules.Memory + Zoom), "Not remembered for the next game either");
            Wait(TipRules.Rest);
            Come(Saved);
            Wait(60);
            Come(Zoom);
        }

        [Test]
        public void OnlyWhatMayComeIsShown()
        {
            Assert.Throws<InvalidOperationException>(() => _rules.Show(Choose, Words), "Nothing went wrong");
            _rules.MarkDone(Reset);
            Assert.Throws<InvalidOperationException>(() => _rules.Show(Reset, Words), "Known already");
            Assert.IsNull(_rules.Current);
        }

        // It runs for as long as the game does.
        [Test]
        public void EveryFrameMakesNoGarbage()
        {
            Come(Reset);
            _rules.Tick(_now);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var due = 0;
            for (var i = 0; i < 1000; i++)
            {
                _rules.Tick(_now + 0.001 * i);
                due += _rules.Due == null ? 0 : 1;
            }
            var made = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, made);
            Assert.AreEqual((0, Reset), (due, _rules.Current));
        }

        // The player closes the game and starts it again.
        private void Restart()
        {
            _left.Clear();
            _rules = new TipRules(Tips, Preferences.Store);
            _rules.Left += (id, why) => _left.Add((id, why));
            _rules.Tick(_now);
        }

        private void Come(string id)
        {
            Assert.IsTrue(_rules.Happen(id), $"{id} may come");
            _rules.Show(id, Words);
            Assert.AreEqual(id, _rules.Current);
            Assert.IsTrue(_rules.Visible);
        }

        private void Wait(double seconds)
        {
            // In steps that count in full, so that a tip leaves about when it would in the game.
            var until = _now + seconds;
            while (_now < until)
            {
                _now = Math.Min(_now + MessageTime.LongestStep, until);
                _rules.Tick(_now);
            }
        }

        private void AssertLeft(string id, MessageEnd why)
        {
            Assert.IsNull(_rules.Current);
            Assert.AreEqual((id, why), _left[^1]);
        }

        private sealed class SavingStore : IPreferences
        {
            private readonly IPreferences _store;

            internal int Written;
            internal int Unsaved;

            internal SavingStore(IPreferences store)
            {
                _store = store;
            }

            public bool Has(string key) => _store.Has(key);
            public int GetInt(string key, int fallback) => _store.GetInt(key, fallback);
            public float GetFloat(string key, float fallback) => _store.GetFloat(key, fallback);
            public string GetString(string key, string fallback) => _store.GetString(key, fallback);

            public void SetInt(string key, int value)
            {
                Count();
                _store.SetInt(key, value);
            }

            public void SetFloat(string key, float value)
            {
                Count();
                _store.SetFloat(key, value);
            }

            public void SetString(string key, string value)
            {
                Count();
                _store.SetString(key, value);
            }

            public void Delete(string key)
            {
                Count();
                _store.Delete(key);
            }

            public void Save()
            {
                Unsaved = 0;
                _store.Save();
            }

            private void Count()
            {
                Written++;
                Unsaved++;
            }
        }
    }
}
