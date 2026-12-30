using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // A saved ship that does not open, in the list behind Open.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator AShipThatDoesNotOpenIsGreySaysWhyAndMakesWay()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var bench = JsonUtility.ToJson(_yard.Draft.Blueprint);
            foreach (var (fault, name, time, note) in new[]
                {
                    ("newer", "Tug <b>boat</b>", null, "Needs a newer version"), ("part", "Tug <b>boat</b>", null, "Unknown part"),
                    ("damaged", "2026-12-01", "14:05", "Damaged")
                })
            {
                WriteBrokenShip(fault);
                var broken = File.ReadAllBytes(_yard.DraftPath);
                Press("open");
                yield return null;
                yield return null;
                AssertFile(name, time, note);
                var row = _root.Q("design-saved");
                Assert.IsFalse(row.enabledInHierarchy, $"{fault} does not open");
                Assert.AreEqual(1, row.resolvedStyle.opacity, 0.01f, $"{fault}: grey by its colours, still easy to read");
                Assert.AreEqual(TextAnchor.MiddleLeft, _root.Q("design-saved-note").resolvedStyle.unityTextAlign, $"{fault}: in line with Mochi");
                AssertColour(PaletteTests.Named("locked-ink"), _root.Q("design-saved-name").resolvedStyle.color, fault);
                Assert.AreEqual("triangle-alert", row.Q(className: "mark").resolvedStyle.backgroundImage.texture?.name, fault);
                Tap("design-saved");
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), $"{fault}: the list stays");
                Assert.IsTrue(_root.Q("design-saved-delete").enabledInHierarchy, $"{fault} can go");
                Assert.AreEqual(bench, JsonUtility.ToJson(_yard.Draft.Blueprint));
                Press("designs-cancel");
                CollectionAssert.AreEqual(broken, File.ReadAllBytes(_yard.DraftPath), "Looking changes nothing");

                Press("save");
                Assert.AreEqual("Design saved", Status(), fault);
                CollectionAssert.AreEqual(new[] { _yard.DraftPath }, Directory.GetFiles(_folder), $"{fault}: no copy");
                Press("open");
                AssertFile(_yard.Draft.Blueprint.Name, null, null);
                Assert.IsNull(_root.Q("design-saved").Q(className: "mark"));
                Assert.IsNull(_root.Q("design-saved-delete"), "A good save has no bin");
                Press("designs-cancel");
            }
        }

        // One that is in use still looks like a button, so its words lie on another ground than those of a broken one.
        [UnityTest, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator EveryRowIsEasyToReadAlsoOfAFileInUse()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShip("damaged");
            Press("open");
            yield return null;
            yield return null;
            CheckWords();
            Press("designs-cancel");
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Press("open");
                yield return null;
                yield return null;
                CheckWords();
                var busy = _root.Q<Label>("design-saved-note");
                Assert.AreEqual("Cannot be read right now", busy.text);
                AssertColour(PaletteTests.Named("button"), PaletteTests.Face(busy.GetFirstAncestorOfType<Button>()), "A plain button");
                AssertColour(PaletteTests.Named("button-ink-quiet"), busy.resolvedStyle.color, "Quiet, but for this ground");
            }

            void CheckWords()
            {
                foreach (var word in _root.Q("design-files").Query<Label>().ToList())
                {
                    VisualElement ground = word;
                    while (PaletteTests.Face(ground).a <= 0)
                    {
                        ground = ground.parent;
                    }
                    Assert.AreEqual(1, PaletteTests.Face(ground).a, word.name);
                    Assert.GreaterOrEqual(PaletteTests.Contrast(word.resolvedStyle.color, PaletteTests.Face(ground)), 4.5f, $"{word.name} on {ground.name}");
                }
            }
        }

        [UnityTest]
        public IEnumerator DeletingAShipAsksFirst()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShip("part");
            var design = _root.Q("design");
            Press("open");
            yield return null;
            foreach (var cancel in new Action[] { () => Press("ask-cancel"), () => Key(KeyCode.Escape) })
            {
                Press("design-saved-delete");
                yield return null;
                Assert.IsTrue(Shown(_root.Q("ask")));
                Assert.AreEqual(1, PaletteTests.Face(_root.Q("ask-box")).a, 0.001f, "No row shows through the question");
                Assert.AreEqual("Delete Tug <b>boat</b>?", _root.Q<Label>("ask-question").text);
                Assert.IsFalse(_root.Q<Label>("ask-question").enableRichText, "The name is only ever text");
                Assert.AreEqual("A newer version of the game could still open it. You cannot undo this.", _root.Q<Label>("ask-note").text);
                Assert.AreEqual("Delete", _root.Q<Button>("ask-yes").text);
                Assert.AreSame(_root.Q("ask-cancel"), _root.panel.focusController.focusedElement, "Enter keeps the ship");
                cancel();
                yield return null;
                Assert.IsFalse(Shown(_root.Q("ask")));
                Assert.IsTrue(design.ClassListContains("choosing"), "Back in the list");
                Assert.AreSame(_root.Q("design-saved-delete"), _root.panel.focusController.focusedElement);
                Assert.IsFalse(_root.Q("name-tip").ClassListContains("shown"), "The player just used it, so it is not named");
                Assert.IsTrue(File.Exists(_yard.DraftPath));
            }
            _root.Q("design-mochi").Focus();
            yield return null;
            _root.Q("design-saved-delete").Focus();
            yield return null;
            Assert.IsTrue(_root.Q("name-tip").ClassListContains("shown"), "Keys that get there on their own are told what it does");

            Press("design-saved-delete");
            Press("ask-yes");
            yield return null;
            yield return null;
            yield return null;
            CollectionAssert.IsEmpty(Directory.GetFiles(_folder));
            Assert.IsTrue(design.ClassListContains("choosing"), "Mochi is still there to open");
            Assert.IsNull(_root.Q("design-saved"));
            Assert.AreSame(_root.Q("design-mochi"), _root.panel.focusController.focusedElement);

            // Nothing could open this one, so there is nothing to hope for. The list and its question follow the language.
            WriteBrokenShip("damaged");
            Press("open");
            Press("design-saved-delete");
            Assert.AreEqual("You cannot undo this.", _root.Q<Label>("ask-note").text);
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                text.Use(text.Set.Find("de"));
                Assert.AreEqual("Beschädigt", _root.Q<Label>("design-saved-note").text);
                StringAssert.EndsWith(" löschen?", _root.Q<Label>("ask-question").text);
                Assert.AreEqual("Löschen", _root.Q<Button>("ask-yes").text);
            }
            finally
            {
                text.Use(text.Source);
            }
            Press("ask-yes");
            CollectionAssert.IsEmpty(Directory.GetFiles(_folder));

            // Reset asks its own question again.
            WriteBrokenShip("damaged");
            Press("designs-cancel");
            Press("reset");
            Assert.AreEqual("Reset the design?", _root.Q<Label>("ask-question").text);
            Press("ask-yes");
            Assert.IsTrue(File.Exists(_yard.DraftPath));
        }

        [UnityTest]
        public IEnumerator AShipWithoutANameIsKnownByItsTime()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShip("damaged");
            var culture = CultureInfo.CurrentCulture;
            try
            {
                // Its calendar is 543 years ahead.
                CultureInfo.CurrentCulture = new CultureInfo("th-TH");
                Press("open");
                AssertFile("2026-12-01", "14:05", "Damaged");
                Press("design-saved-delete");
                Assert.AreEqual("Delete 2026-12-01 14:05?", _root.Q<Label>("ask-question").text);
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
            }
        }

        // Enter must not open a saved ship over the bench right after.
        [UnityTest]
        public IEnumerator ResetOverTheListGivesTheKeysBackToTheShip()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShip("damaged");
            foreach (var answer in new[] { "ask-cancel", "ask-yes" })
            {
                LoadMochi();
                Press("open");
                Press("design-saved-delete");
                Press("ask-cancel");
                Press("reset");
                yield return null;
                Press(answer);
                yield return null;
                yield return null;
                Assert.AreSame(_root.Q("space"), _root.panel.focusController.focusedElement, answer);
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), $"{answer}: the list is not what was asked about");
                Press("designs-cancel");
            }
        }

        // Wherever the list has scrolled to.
        [UnityTest]
        public IEnumerator TheWayOutOfTheListStaysInSight()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            WriteBrokenShip("damaged");
            try
            {
                foreach (var (name, width, height, dpi) in Phones.Prepend((Name: "Desktop", Width: 1600, Height: 900, Dpi: 96f)))
                {
                    foreach (var size in new[] { 100, 130 })
                    {
                        var where = $"{name} at {size}%";
                        UiSize.Choose(size);
                        yield return UseScreen(width, height, dpi);
                        yield return Open("design");
                        Press("open");
                        LengthenList();
                        yield return null;
                        yield return null;
                        var compact = _root.Q("yard").ClassListContains("compact");
                        var way = _root.Q<Button>(compact ? "designs-close" : "designs-cancel");
                        Assert.IsTrue(Shown(way), where);
                        Assert.IsFalse(Shown(_root.Q(compact ? "designs-cancel" : "designs-close")), $"{where}: one is enough");
                        if (compact)
                        {
                            Assert.AreEqual("x", way.resolvedStyle.backgroundImage.texture?.name, where);
                            Assert.AreEqual("Cancel", way.tooltip, where);
                        }
                        var list = _root.Q<ScrollView>("choices");
                        var place = Box(way);
                        var most = list.contentContainer.layout.height - list.contentViewport.layout.height;
                        Assert.Greater(most, 0, $"{where}: more than fits");
                        foreach (var offset in new[] { 0, most / 2, most })
                        {
                            list.scrollOffset = new Vector2(0, offset);
                            yield return null;
                            yield return null;
                            Assert.AreEqual(place, Box(way), where);
                            Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, place), $"{where}: {place}");
                            // The window is a little wider than its rows, for their shadows, and the way out may lie on that.
                            var (window, rows) = (list.contentViewport.worldBound, _root.Q("design-files").worldBound);
                            Assert.IsFalse(Rect.MinMaxRect(rows.xMin, window.yMin, rows.xMax, window.yMax).Overlaps(place), $"{where}: {place} on the rows");
                            foreach (var other in new[] { _root.Q("launch"), _root.Q("history"), _root.Q("tray") })
                            {
                                Assert.IsFalse(Shown(other) && other.worldBound.Overlaps(place), $"{where}: {place} on {other.name}");
                            }
                        }
                        CheckFingers(_root.Q("designs"), where);
                        way.Focus();
                        Press(way.name);
                        yield return null;
                        Assert.IsFalse(_root.Q("name-tip").ClassListContains("shown"), $"{where}: a name for what is gone");
                        Assert.IsFalse(_root.Q("design").ClassListContains("choosing"), where);
                        Assert.AreSame(_root.Q("space"), _root.panel.focusController.focusedElement, where);
                    }
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator ALongNameLeavesRoomForTheAnswers()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var good = WriteDesign("Comet");
            // As long as a name can be, in words and in one piece.
            var names = new[] { "The wonderfully long way home with many more words than a tag", new string('W', 61) };
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("design");
                var question = _root.Q<Label>("ask-question");
                foreach (var name in names)
                {
                    File.WriteAllText(_yard.DraftPath, good.Replace("Comet", name).Replace("hold.standard", "hold.gone"));
                    Press("open");
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        // Its font, by which the name is cut.
                        yield return null;
                        yield return null;
                        var around = text.Format("yard.deleteAsk", "name", "|").Split('|');
                        var where = $"{language.Code}: {name}";
                        Press("design-saved-delete");
                        yield return null;
                        yield return null;
                        var box = _root.Q("ask-box");
                        Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, box.worldBound), $"{where}: {box.worldBound}");
                        CheckFit(box, where);
                        CheckFingers(box, where);
                        StringAssert.StartsWith(around[0] + name[..8], question.text, where);
                        StringAssert.EndsWith("…" + around[1], question.text, where);
                        var line = question.MeasureTextSize("A", 0, VisualElement.MeasureMode.Undefined, 0,
                            VisualElement.MeasureMode.Undefined).y;
                        Assert.Less(question.layout.height, 2.5f * line, $"{where}: two lines at most");
                        Press("ask-cancel");
                    }
                    Press("designs-close");
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        [UnityTest]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator AShipInUseSaysSoAndIsNotLost()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            var old = File.ReadAllBytes(_yard.DraftPath);
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Press("open");
                AssertInUse();
                Press("designs-cancel");
                Press("save");
                Assert.AreEqual("Could not save the design", Status());
                AssertInUse();
                Press("designs-cancel");
            }
            CollectionAssert.AreEqual(old, File.ReadAllBytes(_yard.DraftPath));

            Press("save");
            Assert.AreEqual("Could not save the design", Status(), "The player never saw whose it is");
            CollectionAssert.AreEqual(old, File.ReadAllBytes(_yard.DraftPath));
            AssertFile("Comet", null, null);
            Press("designs-cancel");
            Press("save");
            Assert.AreEqual("Design saved", Status(), "Now it is known what goes");
            CollectionAssert.AreNotEqual(old, File.ReadAllBytes(_yard.DraftPath));

            WriteBrokenShip("damaged");
            Press("open");
            LogAssert.Expect(LogType.Warning, new Regex("Could not delete"));
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Press("design-saved-delete");
                Press("ask-yes");
            }
            Assert.AreEqual("Could not delete the design", Status());
            Assert.IsFalse(_root.Q("design").ClassListContains("choosing"), "The message is in sight");
            Assert.IsTrue(File.Exists(_yard.DraftPath));

            void AssertInUse()
            {
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), "The list shows what is in the way");
                Assert.AreEqual("Cannot be read right now", _root.Q<Label>("design-saved-note").text);
                Assert.IsTrue(_root.Q("design-saved").enabledInHierarchy, "It may open a moment later");
                Assert.IsNull(_root.Q("design-saved-delete"));
            }
        }

        [UnityTest]
        public IEnumerator AShipThatDoesNotOpenFitsPhonesInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                foreach (var size in new[] { 100, 130 })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                    yield return Open("design");
                    // With a name, with a time in its place, and with the longest reason.
                    foreach (var fault in new[] { "part", "damaged", "newer" })
                    {
                        WriteBrokenShip(fault);
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            var where = $"{language.Code} at {size}%, {fault}";
                            Press("open");
                            yield return null;
                            yield return null;
                            yield return null;
                            CheckRow(where);
                            var (window, bin) = (_root.Q<ScrollView>("choices").contentViewport, _root.Q("design-saved-delete"));
                            bin.Focus();
                            yield return null;
                            yield return null;
                            Assert.IsTrue(Inside(window.worldBound, bin.worldBound), $"{where}: the bin in sight");
                            Press("design-saved-delete");
                            yield return null;
                            yield return null;
                            CheckFit(_root.Q("ask-box"), where);
                            CheckFingers(_root.Q("ask-box"), where);
                            Press("ask-cancel");
                            Press("designs-cancel");
                        }
                    }
                    text.Use(text.Source);
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        // Its words, its bin and the soft ends of the list.
        private void CheckRow(string where)
        {
            var list = _root.Q("designs");
            CheckFingers(list, where);
            foreach (var label in list.Query<Label>(className: "design-time").ToList())
            {
                // The time, and the date in place of a name, show in full. Times may shrink from 13 to 11 points.
                CheckWidth(label, 11f / 13);
                CheckWidth(list.Q<Label>("design-saved-name"), 1);
            }
            foreach (var fade in _root.Q("choices").Query(className: "fade").ToList())
            {
                Assert.AreEqual(8, fade.resolvedStyle.height, 0.5f, $"{where}: thin, so that the reasons stay clear of it");
            }
            var window = _root.Q<ScrollView>("choices").contentViewport;
            var (open, bin) = (_root.Q("design-saved"), _root.Q("design-saved-delete"));
            Assert.LessOrEqual(open.worldBound.xMax, window.worldBound.xMax + 0.5f, where);
            Assert.LessOrEqual(open.Q(className: "design-words").layout.yMax, open.layout.height + 0.5f, $"{where}: the words leave the row");
            Assert.LessOrEqual(bin.worldBound.xMax, window.worldBound.xMax + 0.5f, where);
            Assert.IsFalse(open.worldBound.Overlaps(bin.worldBound), $"{where}: under its bin");

            void CheckWidth(Label label, float shrunk)
            {
                var width = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
                Assert.LessOrEqual(width * shrunk, label.contentRect.width + 1, $"{where}: '{label.text}'");
            }
        }

        // From a newer version, with a part that nobody knows, or without anything that can be read.
        private void WriteBrokenShip(string fault)
        {
            var good = WriteDesign("Tug <b>boat</b>");
            File.WriteAllText(_yard.DraftPath, fault switch
            {
                "newer" => good.Replace("\"Version\":2", "\"Version\":3"), "part" => good.Replace("hold.standard", "hold.gone"), _ => "damaged"
            });
            File.SetLastWriteTime(_yard.DraftPath, new DateTime(2026, 12, 1, 14, 5, 0));
        }

        // Two designs only slide on the smallest phone. This makes the open list slide everywhere.
        private VisualElement LengthenList(bool above = false)
        {
            var filler = new VisualElement { style = { height = 1000, flexShrink = 0 } };
            var files = _root.Q("design-files");
            files.Insert(above ? 0 : files.childCount, filler);
            return filler;
        }

        private void AssertFile(string name, string time, string note)
        {
            Assert.AreEqual(1, _root.Q("design-files").childCount);
            Assert.AreEqual(name, _root.Q<Label>("design-saved-name").text);
            Assert.IsFalse(_root.Q<Label>("design-saved-name").enableRichText, "Only ever text");
            Assert.AreEqual(time, _root.Q<Label>("design-saved-time")?.text, name);
            Assert.AreEqual(note, _root.Q<Label>("design-saved-note")?.text, name);
        }
    }
}
