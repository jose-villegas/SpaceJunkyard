using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // What happens between a tap on a card and the part on the ship.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TheNextPartTapCountsWhileResetFades()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            Press("reset");
            var ask = _root.Q("ask");
            yield return null;
            Assert.IsTrue(Shown(ask));

            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            Assert.IsTrue(Shown(ask), "The picture is still fading");
            var part = _root.Q("tank.standard").worldBound.center;
            Touch(0, part, TouchPhase.Began);
            Touch(0, part, TouchPhase.Ended);
            Assert.IsTrue(_yard.Placing, "The tap belongs to the new design even before the fade ends");
            yield return Within(2, () => !_yard.Placing);
            Assert.AreEqual("tank.standard", Part(1).Id);
        }

        [UnityTest]
        public IEnumerator TappedPartsWaitInLineAndUndoTakesTheNewestBack()
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            var start = Count();
            TapOnly("tank.standard");
            TapOnly("hold.standard");
            TapOnly("frame.beam");
            Assert.AreEqual(start, Count(), "The search goes on beside the game");
            Press("undo");
            yield return Within(5, () => !_yard.Placing);
            Assert.AreEqual(start + 2, Count());
            Assert.AreEqual("tank.standard", Part(start).Id);
            Assert.AreEqual("hold.standard", Part(start + 1).Id);
            Press("undo");
            Press("undo");
            Assert.AreEqual(start, Count(), "Each is an undo step of its own");
        }

        // Whether the count was about it comes back with the part that was chosen before.
        [UnityTest]
        public IEnumerator ATapThatComesToNothingLeavesTheCountWhereItWas([Values] bool undone, [Values] bool tapped)
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            TapOnly("tank.standard");
            _yard.FinishTaps();
            var tank = Count() - 1;
            Assert.AreEqual(tank, Hidden<int>("_selected"));
            if (tapped)
            {
                Hands("ChooseAt", tank, At(Part(tank).Position), false);
            }
            Hands("LetGo");
            typeof(Shipyard).GetField("_count", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, undone ? 1 : 6);
            TapOnly("hold.large");
            if (undone)
            {
                Tap(At(Part(2).Position));
                Assert.AreEqual(2, Hidden<int>("_selected"), "Another one is tapped meanwhile");
                Press("undo");
            }
            else
            {
                _yard.FinishTaps();
                Assert.AreEqual(LocalizerHost.Current.Get("yard.full"), Toast());
            }
            Assert.AreEqual((tank + 1, tank), (Count(), Hidden<int>("_selected")));
            Assert.AreEqual(tapped, _root.Q("tag").parent.ClassListContains("counted"));
            if (!tapped)
            {
                Hands("Count", 2);
                Assert.AreEqual((tank + 1, 2), (Count(), Hidden<int>("_count")), "For the next part");
            }
        }

        [UnityTest]
        public IEnumerator TheCardShowsWaitingDotsWhileAHandPausesPlacement()
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            yield return Settle();
            var start = Count();
            var dots = _root.Q("tank.standard").Q<WaitingDots>("placing");
            TapOnly("tank.standard");
            Assert.IsFalse(dots.Waiting);

            var booster = At(Part(2).Position);
            Touch(0, booster, TouchPhase.Began);
            Assert.IsTrue(Hidden<bool>("_holding"));
            yield return Within(3, () => dots.Waiting && dots.Moving);
            Assert.IsTrue(_yard.Placing);
            Assert.AreEqual(start, Count());

            Touch(0, booster, TouchPhase.Ended);
            yield return Within(3, () => !_yard.Placing);
            Assert.AreEqual(start + 1, Count());
            Assert.IsFalse(dots.Waiting || dots.Moving);
        }

        [UnityTest]
        public IEnumerator AChangedShipIsSearchedAgainAndAnotherOneForgetsTheTap()
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            var start = Count();
            TapOnly("tank.standard");
            _yard.Draft.Remove(start - 1);
            yield return Within(5, () => !_yard.Placing);
            Assert.AreEqual(start, Count());
            Assert.AreEqual("tank.standard", Part(start - 1).Id);

            TapOnly("tank.standard");
            Hands("ResetDraft");
            Assert.IsFalse(_yard.Placing);
            var left = Count();
            yield return null;
            yield return null;
            Assert.AreEqual(left, Count());
        }

        [UnityTest]
        public IEnumerator SaveWaitsForTheTappedPart()
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            var start = Count();
            TapOnly("tank.standard");
            TapOnly("hold.standard");
            Press("save");
            yield return Within(5, () => !_yard.Placing);
            Assert.AreEqual("Design saved", Toast());
            Hands("ResetDraft");
            OpenSaved();
            Assert.AreEqual(start + 2, Count());
        }

        [UnityTest]
        public IEnumerator LaunchTakesTheTappedPartAlong()
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            var start = Count();
            TapOnly("tank.standard");
            Press("launch");
            Assert.IsTrue(_yard.Placing, "It waits for the part");
            yield return EnterFlight();
            Assert.AreEqual(start + 1, ShipDesign.Read(World, Ship(World), "Mochi").Parts.Count);
            Assert.AreEqual(50, Cash(World), "Mochi and the tank are paid for");
        }

        [UnityTest]
        public IEnumerator LaunchIsOffWhenTheTappedPartsHaveNoRoom()
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            var start = Count();
            Hands("Count", 6);
            TapOnly("hold.large");
            Press("launch");
            yield return Within(5, () => !_yard.Placing);
            Assert.AreEqual("No room for more parts", Toast());
            yield return Settle();
            yield return null;
            Assert.IsFalse(Hidden<bool>("_launching") || Hidden<bool>("_departing") || Hidden<bool>("_launched"));
            Assert.AreEqual((start, 0), (Count(), Launches()));
        }

        [UnityTest]
        public IEnumerator RemovingAHeldPartCancelsTheActionWaitingForATap([Values("launch", "save")] string action)
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            yield return Settle();
            var start = Count();
            var saved = File.ReadAllText(_yard.DraftPath);
            TapOnly("tank.standard");
            Press(action);
            Assert.IsNotNull(Hidden<System.Action>("_afterTaps"));

            var booster = At(Part(2).Position);
            Touch(0, booster, TouchPhase.Began);
            Assert.IsTrue(Hidden<bool>("_holding"));
            yield return null;
            Assert.IsTrue(_yard.Placing);
            Press("remove");
            Assert.IsTrue(_yard.Placing);
            Assert.IsNull(Hidden<System.Action>("_afterTaps"));

            yield return Settle();
            Assert.AreEqual(start, Count(), "One booster was removed and the waiting tank was placed");
            Assert.AreEqual("tank.standard", Part(start - 1).Id);
            Assert.AreEqual(0, Launches());
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath));
        }

        [UnityTest]
        public IEnumerator AResetQuestionCancelsTheActionWaitingForATap([Values("launch", "save")] string action)
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            var start = Count();
            var saved = File.ReadAllText(_yard.DraftPath);
            TapOnly("tank.standard");
            Press(action);
            Assert.IsNotNull(Hidden<System.Action>("_afterTaps"));

            Press("reset");
            Assert.IsFalse(Shown(_root.Q("ask")), "The part first");
            yield return Within(5, () => Shown(_root.Q("ask")));
            Assert.AreEqual("Reset the design?", _root.Q<Label>("ask-question").text);
            Assert.IsNull(Hidden<System.Action>("_afterTaps"));
            yield return Settle();
            Assert.IsTrue(Shown(_root.Q("ask")), "The question was left open");
            Assert.AreEqual(start + 1, Count(), "The part was placed");
            Assert.AreEqual(0, Launches());
            Assert.AreEqual(saved, File.ReadAllText(_yard.DraftPath));
        }

        // By its button, and when its scene goes without another update.
        [UnityTest]
        public IEnumerator LeavingTheYardForgetsTheTappedPart()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            var design = JsonUtility.ToJson(ShipDesign.Read(World, Ship(World), "Mochi"));
            foreach (var torn in new[] { false, true })
            {
                yield return OpenBay();
                TapOnly("tank.standard");
                if (torn)
                {
                    yield return TearDownYard();
                }
                else
                {
                    Press("cancel");
                    Assert.IsFalse(_yard.Placing);
                    yield return LeaveBay();
                }
                Assert.AreEqual(400, Cash(World), $"{torn}");
                Assert.AreEqual(design, JsonUtility.ToJson(ShipDesign.Read(World, Ship(World), "Mochi")), $"{torn}");
            }
        }

        [UnityTest]
        public IEnumerator UndoAndLeavingARefitWithBalanceMarksClearTheQueuedTaps()
        {
            yield return new EnterPlayMode();
            var old = YardBalanceMode.Read();
            try
            {
                YardBalanceMode.Store(YardBalanceMode.Visibility.Always);
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return MoorMochi();
                var ship = Ship(World);
                var cash = Cash(World);
                var design = JsonUtility.ToJson(ShipDesign.Read(World, ship, "Mochi"));
                yield return OpenBay();
                yield return Settle();
                var draft = _yard.Draft;
                var before = JsonUtility.ToJson(draft.Blueprint);
                var marks = Hidden<YardBalanceMarks>("_balanceMarks").Root;
                yield return Within(5, () => marks.activeInHierarchy);

                var dots = _root.Q("tank.standard").Q<WaitingDots>("placing");
                TapOnly("tank.standard");
                var undone = TapWorker();
                var booster = At(Part(2).Position);
                Touch(0, booster, TouchPhase.Began);
                Assert.IsTrue(Hidden<bool>("_holding"));
                yield return Within(5, () => dots.Waiting);
                Press("undo");
                Touch(0, booster, TouchPhase.Ended);
                Assert.IsFalse(_yard.Placing || Hidden<SpotTask>("_spot").Running);
                Assert.IsFalse(dots.Waiting || dots.Moving);
                Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));
                Assert.IsTrue(marks.activeInHierarchy);

                TapOnly("hold.standard");
                var cancelled = TapWorker();
                var preview = Hidden<YardBalancePreview>("_balancePreview");
                Press("cancel");
                Assert.IsFalse(_yard.Placing || Hidden<SpotTask>("_spot").Running);
                Assert.IsNull(Hidden<System.Action>("_afterTaps"));
                yield return LeaveBay();

                const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                var balance = (JobHandle)typeof(YardBalancePreview).GetField("_worker", hidden).GetValue(preview);
                yield return Within(5, () => undone.IsCompleted && cancelled.IsCompleted && balance.IsCompleted);
                Assert.IsFalse((bool)typeof(YardBalancePreview).GetField("_running", hidden).GetValue(preview));
                Assert.IsFalse(Hidden<ShipCheck>("_check").Running);
                Assert.IsTrue(marks == null, "Balance marks must leave with the refit");
                Assert.AreEqual(before, JsonUtility.ToJson(draft.Blueprint));
                Assert.AreEqual(design, JsonUtility.ToJson(ShipDesign.Read(World, ship, "Mochi")));
                Assert.AreEqual(cash, Cash(World));
            }
            finally
            {
                YardBalanceMode.Store(old);
            }
        }

        private JobHandle TapWorker()
        {
            var spot = Hidden<SpotTask>("_spot");
            Assert.IsTrue(spot.Running);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            return (JobHandle)typeof(SpotTask).GetField("_job", hidden).GetValue(spot);
        }

        private IEnumerator OpenTapYard()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
        }

        // As a finger does, without waiting for the part.
        private void TapOnly(string module)
        {
            var center = _root.Q(module).worldBound.center;
            Touch(0, center, TouchPhase.Began);
            Touch(0, center, TouchPhase.Ended);
            Assert.IsTrue(_yard.Placing, module);
        }
    }
}
