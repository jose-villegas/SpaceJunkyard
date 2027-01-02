using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The name of a design, and what Save, Rename and Save as new make of it.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator RenameKeepsTheSavedPartsAndSaveAsNewKeepsBothDesigns()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            Press("save");
            Assert.AreEqual("Mochi 2", Typed.value, "Mochi is taken");
            Press("name-save");
            yield return DesignStored();
            var first = _yard.DraftPath;
            var parts = Count();

            Tap("tank.standard");
            yield return RenameTo("Courier");
            Assert.AreEqual("Courier", ShownName());
            Assert.AreEqual(first, _yard.DraftPath);
            Assert.AreEqual(("Courier", parts), Stored(first), "The new tank still needs Save");

            // The name it has is a name for a copy: the next tap saves that.
            Press("name-edit");
            Press("name-save");
            Assert.IsTrue(Naming);
            Assert.AreEqual("Courier 2", Typed.value);
            Press("name-save");
            yield return DesignStored();
            Assert.AreNotEqual(first, _yard.DraftPath);
            Assert.AreEqual(("Courier", parts), Stored(first), "The first stays as it was last saved");
            Assert.AreEqual(("Courier 2", parts + 1), Stored(_yard.DraftPath));

            // Undo goes back in the copy, and into no other file.
            Press("undo");
            Assert.AreEqual("Courier 2", ShownName());
            Press("save");
            yield return DesignStored();
            Assert.AreEqual(("Courier 2", parts), Stored(_yard.DraftPath));
            Press("undo");
            Assert.AreEqual(1, Count(), "Before Mochi");
            Press("save");
            Assert.IsTrue(Naming, "That ship is in no file");
            Press("name-save");
            yield return DesignStored();
            CollectionAssert.AreEquivalent(new[] { "Courier", "Courier 2", "My ship" }, Names());
        }

        [UnityTest]
        public IEnumerator ATakenNameAsksBeforeItReplacesAndStaysAfterCancelOrAFailure()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            var other = _yard.DraftPath;
            var kept = File.ReadAllText(other);
            SaveShip("Tug");
            yield return DesignStored();
            var own = _yard.DraftPath;
            yield return RenameTo("hAULER");
            Assert.AreEqual("Name already used", _root.Q<Label>("name-reason").text);
            Assert.AreEqual(("Replace", ButtonRole.TakeLight, ButtonRole.Refused), NameButtons(), "It says so before the tap");
            Typed.value = "Free";
            Assert.AreEqual(("Save as new", ButtonRole.GoLight, ButtonRole.GoLight), NameButtons());
            Typed.value = "Tug";
            Assert.AreEqual(("Save as new", ButtonRole.GoLight, ButtonRole.GoLight), NameButtons(), "Its own name");
            Typed.value = "Mochi";
            Assert.AreEqual(("Save as new", ButtonRole.Refused, ButtonRole.Refused), NameButtons());
            Typed.value = "hAULER";
            Assert.AreEqual(("Replace", ButtonRole.TakeLight, ButtonRole.Refused), NameButtons());
            Press("name-save");
            yield return null;
            Assert.AreEqual("Replace Hauler?", _root.Q<Label>("ask-question").text);
            Press("ask-cancel");
            yield return Within(2, () => !Shown(_root.Q("ask")));
            Assert.AreEqual("hAULER", Typed.text, "What was typed stays");
            Assert.AreEqual(kept, File.ReadAllText(other));

            // Something changes the other design while the question is open: nothing that was not shown is replaced.
            Press("name-save");
            File.WriteAllText(other, kept + " ");
            yield return Seconds(Question.SettleSeconds);
            LogAssert.Expect(LogType.Warning, new Regex("Could not save the draft"));
            Press("ask-yes");
            yield return Within(4, () => Toast() == "Could not save the design");
            Assert.AreEqual(kept + " ", File.ReadAllText(other));
            Assert.IsTrue(Naming);
            Assert.AreEqual(own, _yard.DraftPath, "The bench is still the same design");

            yield return Within(2, () => !Shown(_root.Q("ask")));
            Press("name-save");
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            yield return DesignStored();
            Assert.AreEqual(other, _yard.DraftPath);
            Assert.AreEqual(("Hauler", 1), Stored(other));
            Assert.AreEqual(("Tug", 1), Stored(own));
        }

        [UnityTest]
        public IEnumerator TwoQuickTapsSaveOneDesignAndAFailedOneKeepsTheName()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var release = HoldDesignWrites();
            try
            {
                Press("save");
                Typed.value = "Twin";
                Press("name-save");
                Press("name-save");
                Press("name-save");
                Assert.IsTrue(Naming, "Until it is stored");
            }
            finally
            {
                ResumeDesignWrites(release);
            }
            yield return DesignStored();
            Assert.IsFalse(Naming);
            CollectionAssert.AreEqual(new[] { "Twin" }, Names());

            var path = _yard.DraftPath;
            LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.Fails);
            LogAssert.Expect(LogType.Warning, new Regex("Could not save the draft"));
            Press("name-edit");
            Typed.value = "Other";
            Press("name-save");
            yield return Within(4, () => Toast() == "Could not save the design");
            LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.None);
            Assert.IsTrue(Naming);
            Assert.AreEqual("Other", Typed.text);
            Assert.AreEqual(path, _yard.DraftPath);
        }

        [UnityTest]
        public IEnumerator BackLeavesTheKeyboardFirstAndThenTheName()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Press("name-edit");
            yield return Within(2, () => Writing());
            Typed.value = "Half";
            foreach (var key in new[] { KeyCode.Return, KeyCode.Escape })
            {
                Key(key);
                yield return null;
                Assert.IsFalse(Writing(), $"{key}");
                Assert.IsTrue(Naming, $"{key} only leaves the field");
                Assert.AreEqual("Half", Typed.text, $"{key}");
                Typed.Focus();
                yield return Within(2, () => Writing());
            }
            Key(KeyCode.Escape);
            yield return null;
            // The keys come from the root now.
            using (var back = KeyDownEvent.GetPooled('\0', KeyCode.Escape, EventModifiers.None))
            {
                back.target = _root.panel.visualTree;
                _root.panel.visualTree.SendEvent(back);
            }
            yield return null;
            Assert.IsFalse(Naming);
            Assert.AreEqual("My ship", ShownName(), "Nothing was named");

            bool Writing() => _root.focusController.focusedElement is VisualElement focused && (focused == Typed || Typed.Contains(focused));
        }

        [UnityTest]
        public IEnumerator UndoToAnotherDesignTakesTheNameFieldAlong()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            SaveShip("Hauler");
            yield return DesignStored();
            LoadMochi();
            SaveShip("Tug");
            yield return DesignStored();
            var tug = _yard.DraftPath;

            // Done under the name of an unsaved ship, when Undo has brought Tug back.
            LoadMochi();
            Press("name-edit");
            Typed.value = "Foo";
            Press("undo");
            Assert.IsFalse(Naming);
            Press("name-keep");
            Assert.AreEqual("Tug", ShownName());
            Press("save");
            yield return DesignStored();
            Assert.AreEqual("Tug", Stored(tug).Name);

            // A copy that still waits for the files is not made of Hauler, and after Back nothing asks about it.
            foreach (var (name, leave) in new[] { ("Hauler", "designs-close"), ("Copy", "undo") })
            {
                var release = HoldDesignWrites();
                try
                {
                    Press("save");
                    Press("name-edit");
                    Typed.value = name;
                    Press("name-save");
                    Press(leave);
                    Assert.IsFalse(Naming, leave);
                }
                finally
                {
                    ResumeDesignWrites(release);
                }
                yield return Within(4, () => !DesignWrites.Pending);
                yield return Seconds(0.2f);
                Assert.IsFalse(Shown(_root.Q("ask")), leave);
                CollectionAssert.AreEqual(new[] { "Hauler", "Tug" }, Names(), leave);
            }
            Assert.AreEqual("Hauler", ShownName());

            // Rename, when Undo has brought Hauler back.
            Pick("design-mochi");
            SaveShip("Van");
            yield return DesignStored();
            Press("name-edit");
            Typed.value = "Van XL";
            Press("undo");
            Assert.IsFalse(Naming);
            Press("name-rename");
            yield return Within(4, () => !DesignWrites.Pending);
            Assert.AreEqual("Hauler", ShownName());
            CollectionAssert.AreEqual(new[] { "Hauler", "Tug", "Van" }, Names());
        }

        [UnityTest]
        public IEnumerator SaveDuringARenameKeepsTheNewNameAndTheFieldOpenedSince()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            // The first save ends under a name view that was opened for a ship without a file.
            var release = HoldDesignWrites();
            try
            {
                SaveShip("Tug");
                Press("designs-close");
                Press("name-edit");
                Typed.value = "Half";
                Assert.IsTrue(_root.Q("design").ClassListContains(NameView.Draft));
            }
            finally
            {
                ResumeDesignWrites(release);
            }
            yield return Within(4, () => !DesignWrites.Pending && _root.Q("design").ClassListContains(NameView.Saved));
            Assert.AreEqual((true, "Half", "Tug"), (Naming, Typed.text, ShownName()));
            Press("designs-close");
            var path = _yard.DraftPath;

            release = HoldDesignWrites();
            try
            {
                Press("name-edit");
                Typed.value = "Courier";
                Press("name-rename");
                Press("designs-close");
                Tap("tank.standard");
                Press("save");
                Press("name-edit");
                Typed.value = "Half";
            }
            finally
            {
                ResumeDesignWrites(release);
            }
            yield return Within(4, () => !DesignWrites.Pending && ShownName() == "Courier");
            Assert.AreEqual(("Courier", 2), Stored(path));
            Assert.AreEqual((true, "Half"), (Naming, Typed.text));
        }

        [UnityTest]
        public IEnumerator ANameThatCannotBeUsedFlattensItsButtonsAndATapSaysWhy()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var tooLong = new string('x', 62);
            Press("name-edit");
            foreach (var (name, reason) in new[] { ("  ", "yard.nameBlank"), (tooLong, "yard.nameLong"), ("mochi", "yard.nameBuiltIn") })
            {
                Typed.value = "Free";
                Assert.AreEqual(ButtonRole.GoLight, ButtonRole.All.Single(_root.Q("name-keep").ClassListContains));
                Typed.value = name;
                Assert.AreEqual(ButtonRole.Refused, ButtonRole.All.Single(_root.Q("name-keep").ClassListContains), reason);
                Press("name-keep");
                Assert.AreEqual(LocalizerHost.Current.Get(reason), _root.Q<Label>("name-reason").text);
                Assert.IsTrue(Naming);
            }
            Press("designs-close");

            LoadMochi();
            Press("name-edit");
            Assert.AreEqual(("Mochi", ButtonRole.GoLight), (Typed.value, ButtonRole.All.Single(_root.Q("name-keep").ClassListContains)), "It has that name");
            Press("name-keep");
            Assert.IsFalse(Naming);
            Press("save");
            foreach (var name in new[] { "", tooLong, "Mochi" })
            {
                Typed.value = name;
                Assert.AreEqual(ButtonRole.Refused, NameButtons().Save, name);
            }
            Press("designs-close");

            SaveShip("Tug");
            yield return DesignStored();
            Press("name-edit");
            foreach (var name in new[] { "", tooLong })
            {
                Typed.value = name;
                Assert.AreEqual(("Save as new", ButtonRole.Refused, ButtonRole.Refused), NameButtons(), name);
            }
        }

        // Each of its forms, with the longest reasons, on the smallest phone and on a tablet.
        [UnityTest]
        public IEnumerator TheNameViewFitsEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Hauler");
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                foreach (var (width, height, dpi, size) in new[] { (Phones[0].Width, Phones[0].Height, Phones[0].Dpi, 130), (1600, 900, 96f, 100) })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    yield return Open("design");
                    foreach (var mode in new[] { "draft", "first", "saved" })
                    {
                        if (mode == "saved")
                        {
                            SaveShip($"Tug {width}");
                            yield return DesignStored();
                        }
                        Press(mode == "first" ? "save" : "name-edit");
                        Typed.value = new string('x', 62);
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            var where = $"{mode} at {width}, {language.Code}";
                            Press(mode == "draft" ? "name-keep" : "name-save");
                            yield return null;
                            yield return null;
                            Assert.AreEqual(text.Get("yard.nameLong"), _root.Q<Label>("name-reason").text, where);
                            CheckOpenHeader(where);
                            CheckFingers(_root.Q("name-actions"), where);
                            CheckFit(_root.Q("name-actions"), where);
                            CheckFit(_root.Q("name-problem"), where);
                            if (mode != "draft")
                            {
                                Typed.value = "Hauler";
                                yield return Within(4, () => NameButtons().Word == text.Get("yard.replace"));
                                yield return null;
                                CheckFit(_root.Q("name-actions"), $"{where}, Replace");
                                Typed.value = new string('x', 62);
                            }
                        }
                        text.Use(text.Source);
                        Press("designs-close");
                    }
                    // That is in no file, so the next name is for an unsaved ship again.
                    LoadMochi();
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        private bool Naming => _root.Q("design").ClassListContains("naming");
        private TextField Typed => _root.Q<TextField>("ship-name");

        // What the second button says, and how both look.
        private (string Word, string Save, string Rename) NameButtons()
        {
            return (_root.Q("name-save").Q<Label>().text, Role("name-save"), Role("name-rename"));

            string Role(string button) => ButtonRole.All.Single(role => _root.Q(button).ClassListContains(role));
        }

        private string ShownName() => _root.Q("name-edit").Q<Label>().text;

        // Names a ship that is in no file, as a player does.
        private void NameShip(string name)
        {
            Press("name-edit");
            Typed.value = name;
            Press("name-keep");
        }

        private IEnumerator RenameTo(string name)
        {
            Press("name-edit");
            Typed.value = name;
            Press("name-rename");
            yield return Within(4, () => !DesignWrites.Pending && (!Naming || Shown(_root.Q("name-problem"))));
        }

        // The first time a design also gets its name.
        private void SaveShip(string name = null)
        {
            Press("save");
            if (Naming)
            {
                Typed.value = name ?? Typed.value;
                Press("name-save");
            }
        }

        private static (string Name, int Parts) Stored(string path)
        {
            Assert.IsTrue(ShipBlueprintFile.TryLoad(path, ShipBlueprintTests.Catalog(), out var ship, out var error), error);
            return (ship.Name, ship.Parts.Count);
        }

        private string[] Names()
        {
            return new DesignLibrary(Path.GetDirectoryName(_yard.DraftPath), ShipBlueprintTests.Catalog()).List().Select(file => file.Name).ToArray();
        }
    }
}
