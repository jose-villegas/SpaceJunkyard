using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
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

        private VisualElement OnBenchRow() => _root.Q("design-files").Q(className: "chosen");

        // What opens the design with this name, or null.
        private Button Row(string design)
        {
            return _root.Q("design-files").Query<Button>("design-saved").Where(row => row.Q<Label>("design-saved-name")?.text == design).First();
        }
    }
}
