using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // Going from one design to another, and what becomes of changes that were not saved.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator LeavingASavedDesignAsksAboutItsChanges()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            SaveShip("Tug");
            yield return DesignStored();
            var own = _yard.DraftPath;

            // Nothing was changed, so nothing is asked.
            Press("open");
            Assert.AreEqual("On bench", OnBenchRow().Q<Label>("design-saved-note").text);
            SpaceJunkyardTests.Submit(Row("Hauler"));
            Assert.AreEqual("Hauler", ShownName());
            Press("open");
            SpaceJunkyardTests.Submit(Row("Tug"));
            Assert.AreEqual("Tug", ShownName());

            Tap("tank.standard");
            var edited = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Press("open");
            SpaceJunkyardTests.Submit(Row("Tug"));
            Assert.IsFalse(Shown(_root.Q("designs")), "The one on the bench only closes the list");
            Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint));

            Press("open");
            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return null;
            Assert.AreEqual(("Unsaved changes", "Open Hauler?"), (_root.Q<Label>("ask-question").text, _root.Q<Label>("ask-note").text));
            Assert.IsTrue(_root.Q("ask-yes").ClassListContains(ButtonRole.TakeLight), "Undo brings it back");
            yield return AnswerWith("ask-cancel");
            Assert.IsTrue(Shown(_root.Q("designs")));
            Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint));
            yield return Within(2, () => _root.panel.focusController.focusedElement == Row("Hauler"));

            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return AnswerWith("ask-yes");
            Assert.AreEqual("Hauler", ShownName());
            Assert.AreEqual(("Tug", 1), Stored(own), "Not saved");
            Press("undo");
            Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint));

            // A save that fails keeps the ship here.
            LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.Fails);
            LogAssert.Expect(LogType.Warning, new Regex("Could not save the draft"));
            Press("open");
            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return AnswerWith("ask-save");
            yield return Within(4, () => Toast() == "Could not save the design");
            LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.None);
            Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint));

            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return AnswerWith("ask-save");
            yield return Within(4, () => ShownName() == "Hauler");
            Assert.AreEqual(("Tug", 2), Stored(own));
            Assert.IsFalse(Shown(_root.Q("designs")));
        }

        [UnityTest]
        public IEnumerator LeavingAShipWithoutAFileNamesItFirst()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            var other = _yard.DraftPath;
            var kept = File.ReadAllText(other);
            Tap("tank.standard");
            Press("open");
            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return AnswerWith("ask-save");
            yield return Within(2, () => Naming);
            Typed.value = "hauler";
            yield return Within(2, () => NameButtons().Save == ButtonRole.Refused);
            Press("name-save");
            Assert.AreEqual("Use another name to keep both designs", _root.Q<Label>("name-reason").text);
            Assert.IsFalse(Shown(_root.Q("ask")), "The one to open is never replaced");

            Press("designs-close");
            Assert.IsFalse(Naming);
            Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), "Back in the list");
            Assert.AreEqual(2, Count());

            // Undo while the name is asked for forgets where the player wanted to go.
            LoadMochi();
            Tap("tank.standard");
            Press("open");
            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return AnswerWith("ask-save");
            yield return Within(2, () => Naming);
            Press("undo");
            Press("undo");
            Assert.IsFalse(Naming, "Another ship is on the bench");
            Assert.AreEqual(2, Count());
            SaveShip("Tug");
            yield return DesignStored();
            Assert.AreEqual("Tug", ShownName());
            LoadMochi();
            Tap("tank.standard");

            Press("open");
            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return AnswerWith("ask-save");
            yield return Within(2, () => Naming);
            Typed.value = "Van";
            Press("name-save");
            yield return Within(4, () => ShownName() == "Hauler");
            Assert.AreEqual(kept, File.ReadAllText(other));
            CollectionAssert.AreEqual(new[] { "Hauler", "Tug", "Van" }, Names());
        }

        [UnityTest]
        public IEnumerator DeletingTheDesignOnTheBenchLeavesItThereUnsaved()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            SaveShip("Tug");
            yield return DesignStored();
            Press("open");
            var bin = Row("Tug").parent.Q<Button>("design-saved-delete");
            SpaceJunkyardTests.Submit(bin);
            Assert.AreEqual("The ship stays on the bench.", _root.Q<Label>("ask-note").text);
            yield return AnswerWith("ask-yes");
            yield return Within(4, () => Row("Tug") == null);
            Assert.AreEqual("Tug", ShownName());
            yield return Within(2, () => _root.panel.focusController.focusedElement == _root.Q("design-saved-delete"));

            // It is in no file now, so leaving it asks although nothing was changed.
            SpaceJunkyardTests.Submit(Row("Hauler"));
            yield return null;
            Assert.AreEqual("Unsaved changes", _root.Q<Label>("ask-question").text);
            Press("ask-cancel");
        }

        [UnityTest, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator ADesignInUseIsLookedAtAgainWhenItIsTapped()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Press("open");
                yield return LayoutSettles();
                Tap("design-saved");
                Assert.IsFalse(_root.Q("design-saved").enabledInHierarchy);
            }
            yield return LayoutSettles();
            Tap("design-saved");
            Assert.IsTrue(_root.Q("design-saved").enabledInHierarchy);
            Press("design-saved");
            Assert.AreEqual("Hauler", ShownName());
        }

        [UnityTest]
        public IEnumerator TheMarkFollowsTheShipWhileTheListIsOpen()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            SaveShip("Tug");
            yield return DesignStored();
            Press("open");
            SpaceJunkyardTests.Submit(Row("Hauler"));
            Press("open");
            var (hauler, tug) = (Row("Hauler"), Row("Tug"));
            Assert.AreSame(hauler, OnBenchRow());
            Press("undo");
            Assert.AreSame(tug, OnBenchRow(), "The rows stay and only the mark moves");
            Assert.AreSame(hauler, Row("Hauler"));
            Assert.AreEqual("On bench", tug.Q<Label>("design-saved-note").text);
            Assert.IsNull(hauler.Q("design-saved-note"));

            SpaceJunkyardTests.Submit(_root.Q<Button>("design-mochi"));
            Press("open");
            Assert.AreEqual("On bench", _root.Q<Label>("design-built-in").text);
            Tap("tank.standard");
            Assert.AreEqual("Built in", _root.Q<Label>("design-built-in").text, "An edited one is another ship");
            Assert.IsFalse(_root.Q("design-mochi").ClassListContains("chosen"));
            Press("undo");
            Assert.AreEqual("On bench", _root.Q<Label>("design-built-in").text);
        }

        [UnityTest]
        public IEnumerator BackFromTheListWhileItSavesKeepsTheShip()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            SaveShip("Tug");
            yield return DesignStored();
            var own = _yard.DraftPath;
            Tap("tank.standard");
            var edited = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var release = HoldDesignWrites();
            try
            {
                Press("open");
                SpaceJunkyardTests.Submit(Row("Hauler"));
                yield return AnswerWith("ask-save");
                Assert.IsTrue(DesignWrites.Pending);
                Press("designs-close");
                // Even if the list is open again by then.
                Press("open");
            }
            finally
            {
                ResumeDesignWrites(release);
            }
            yield return Within(4, () => !DesignWrites.Pending);
            yield return null;
            yield return null;
            Assert.AreEqual(("Tug", Count()), Stored(own), "The save went on");
            Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        [UnityTest]
        public IEnumerator UndoBringsBackThePartThatWasStillLookingForItsPlace()
        {
            yield return new EnterPlayMode();
            yield return OpenTapYard();
            // The bench has a file of its own.
            var other = ShipBlueprintTests.Mochi();
            other.Name = "Hauler";
            File.WriteAllText(Path.Combine(_folder, "other.json"), JsonUtility.ToJson(other));
            var start = Count();
            Press("open");
            TapOnly("tank.standard");
            SpaceJunkyardTests.Submit(Row("Hauler"));
            Assert.IsTrue(_yard.Placing, "The answer comes before the part has its place");
            ChooseAnswer();
            yield return Within(5, () => ShownName() == "Hauler");
            Press("undo");
            Assert.AreEqual(start + 1, Count());
        }

        // Another program may do that. The game itself waits for its own writes before it asks.
        [UnityTest]
        public IEnumerator ADesignThatChangedBehindTheQuestionIsNotOpened()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var (target, kept) = (_yard.DraftPath, WriteDesign("Hauler"));
            SaveShip("Tug");
            yield return DesignStored();
            foreach (var (answer, name) in new[] { ("ask-yes", "Barge"), ("ask-save", "Ferry") })
            {
                File.WriteAllText(target, kept);
                Tap("tank.standard");
                var edited = JsonUtility.ToJson(_yard.Draft.Blueprint);
                Press("open");
                yield return Within(2, () => Row("Hauler") != null);
                SpaceJunkyardTests.Submit(Row("Hauler"));
                yield return null;
                File.WriteAllText(target, kept.Replace("Hauler", name));
                LogAssert.Expect(LogType.Warning, new Regex("Could not open the draft"));
                yield return AnswerWith(answer);
                yield return Within(4, () => Row(name) != null);
                Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint), answer);
                Press("designs-close");
            }
        }

        [UnityTest]
        public IEnumerator ADeletedRowClosesSmoothlyAndTakesNothingMeanwhile()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                WriteDesign("Hauler");
                SaveShip("Tug");
                yield return DesignStored();
                yield return Open("design");
                Press("open");
                yield return LayoutSettles();
                foreach (var row in new[] { _root.Q("design-mochi"), Row("Hauler"), Row("Tug") })
                {
                    var words = row.Q(className: "design-words").worldBound.xMin - row.worldBound.xMin;
                    Assert.GreaterOrEqual(words, 0.55f * row.resolvedStyle.borderTopLeftRadius - 0.5f, "The words keep clear of the round corner");
                }
                var (open, next) = (Row("Hauler"), Row("Tug").parent);
                var bin = open.parent.Q<Button>("design-saved-delete");
                SpaceJunkyardTests.Submit(bin);
                yield return AnswerWith("ask-yes");
                yield return Within(4, () => open.parent.ClassListContains("leaving"));
                SpaceJunkyardTests.Submit(bin);
                SpaceJunkyardTests.Submit(open);
                Assert.IsFalse(Shown(_root.Q("ask")));
                var (top, last) = (open.parent.layout.yMin, next.layout.yMin);
                yield return Within(2, () =>
                {
                    last = next.panel != null ? next.layout.yMin : last;
                    return Row("Hauler") == null;
                });
                Assert.AreEqual(top, last, 4, "The next row is there before the closed one is gone");
                Assert.AreEqual("Tug", ShownName());
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        private void ChooseAnswer()
        {
            var question = Field<Question>(Hidden<ShipyardHud>("_hud"), "_question");
            Assert.IsTrue(question.IsOpen);
            typeof(Question).GetMethod("Choose", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(question, null);
        }

        private VisualElement OnBenchRow() => _root.Q("design-files").Q(className: "chosen");

        // What opens the design with this name, or null.
        private Button Row(string design)
        {
            return _root.Q("design-files").Query<Button>("design-saved").Where(row => row.Q<Label>("design-saved-name")?.text == design).First();
        }
    }
}
