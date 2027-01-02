using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Tests.UI.Skin;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // A saved ship that does not open, in the list behind Open.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator OpenBuildsOnlyTheRowsNearTheViewport()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var sample = WriteDesign("Tug 000");
            for (var i = 1; i < 80; i++)
            {
                File.WriteAllText(Path.Combine(_folder, $"{i}.json"), sample.Replace("Tug 000", $"Tug {i:000}"));
            }
            Press("open");
            var rows = _root.Q("design-files");
            var choices = _root.Q<ScrollView>("choices");
            yield return Within(4, () => rows.childCount > 0 && choices.verticalScroller.highValue > 1000);
            Assert.AreEqual("Tug 000", rows.Q<Label>("design-saved-name").text);
            Assert.Less(rows.childCount, 40);
            choices.scrollOffset = new Vector2(0, choices.verticalScroller.highValue);
            yield return Within(2, () => rows.Query<Label>("design-saved-name").Last()?.text == "Tug 079");
            Assert.Less(rows.childCount, 40);
            SpaceJunkyardTests.Submit(rows.Query<Button>("design-saved").Last());
            Assert.AreEqual("Tug 079", _yard.Draft.Blueprint.Name);
        }

        [UnityTest]
        public IEnumerator AShipThatDoesNotOpenIsGreySaysWhyAndStays()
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

            }
            var old = _yard.DraftPath;
            Press("save");
            yield return DesignStored();
            CollectionAssert.AreEquivalent(new[] { old, _yard.DraftPath }, Directory.GetFiles(_folder));
            Press("open");
            Assert.AreEqual(2, _root.Q("design-files").childCount);
            Assert.IsNull(_root.Q("design-saved").Q(className: "mark"));
            Assert.IsNotNull(_root.Q("design-saved-delete"), "A good save can also go");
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
            foreach (var cancel in new Action[] { () => Press("ask-cancel"), EscapeAndBack })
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
                yield return Within(2, () => !Shown(_root.Q("ask")));
                Assert.IsFalse(Shown(_root.Q("ask")));
                Assert.IsTrue(design.ClassListContains("choosing"), "Back in the list");
                yield return Within(2, () => _root.panel.focusController.focusedElement == _root.Q("design-saved-delete"));
                Assert.IsFalse(_root.Q("name-tip").ClassListContains("shown"), "The player just used it, so it is not named");
                Assert.IsTrue(File.Exists(_yard.DraftPath));
            }

            void EscapeAndBack()
            {
                Key(KeyCode.Escape);
                using var back = NavigationCancelEvent.GetPooled();
                _root.panel.visualTree.SendEvent(back);
            }

            _root.Q("design-mochi").Focus();
            yield return null;
            KeysTo(_root.Q("design-saved-delete"));
            yield return null;
            Assert.IsTrue(_root.Q("name-tip").ClassListContains("shown"), "Keys that get there on their own are told what it does");

            Press("design-saved-delete");
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            yield return Within(2, () => !Shown(_root.Q("ask")));
            yield return Within(4, () => !DesignWrites.Pending);
            CollectionAssert.IsEmpty(Directory.GetFiles(_folder));
            Assert.IsTrue(design.ClassListContains("choosing"), "Mochi is still there to open");
            Assert.IsNull(_root.Q("design-saved"));
            yield return Within(2, () => _root.panel.focusController.focusedElement == _root.Q("design-mochi"));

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
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            yield return Within(4, () => !DesignWrites.Pending);
            CollectionAssert.IsEmpty(Directory.GetFiles(_folder));

            // Reset asks its own question again.
            WriteBrokenShip("damaged");
            Press("designs-cancel");
            LoadMochi();
            Press("reset");
            Assert.AreEqual("Reset the design?", _root.Q<Label>("ask-question").text);
            yield return Seconds(Question.SettleSeconds);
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
                            Assert.AreEqual("chevron-left", way.Q(className: "sign").resolvedStyle.backgroundImage.texture?.name, where);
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
                            // The way out never overlaps a row, wherever the list scrolls.
                            var (window, rows) = (list.contentViewport.worldBound, _root.Q("design-files").worldBound);
                            Assert.IsFalse(Rect.MinMaxRect(rows.xMin, window.yMin, rows.xMax, window.yMax).Overlaps(place), $"{where}: {place} on the rows");
                            foreach (var other in new[] { _root.Q("launch-panel"), _root.Q("messages"), _root.Q("parts"), _root.Q("design-toggle") })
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
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator AShipInUseSaysSoAndIsNotLost()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            OpenSaved();
            Tap("tank.standard");
            var old = File.ReadAllBytes(_yard.DraftPath);
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Press("open");
                AssertInUse();
                Press("designs-cancel");
                LogAssert.Expect(LogType.Warning, new Regex("Could not save"));
                Press("save");
                yield return Within(4, () => Toast() == "Could not save the design");
            }
            CollectionAssert.AreEqual(old, File.ReadAllBytes(_yard.DraftPath));

            Press("save");
            yield return DesignStored();
            CollectionAssert.AreNotEqual(old, File.ReadAllBytes(_yard.DraftPath));
            SpaceJunkyardTests.Submit(_root.Q("screen-toast").Q<Button>(className: "out"));

            WriteBrokenShip("damaged");
            Press("open");
            LogAssert.Expect(LogType.Warning, new Regex("Could not delete"));
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Press("design-saved-delete");
                yield return Seconds(Question.SettleSeconds);
                Press("ask-yes");
                yield return Within(4, () => Toast() == "Could not delete the design");
            }
            Assert.AreEqual("Could not delete the design", Toast());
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
                            CheckOpenHeader(where);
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

        private void CheckOpenHeader(string where)
        {
            var panel = _root.Q("design");
            var back = _root.Q("designs-close");
            var title = _root.Q("designs-title");
            var fold = Box(_root.Q("design-toggle"));
            var face = back.Q(className: "cell-face");
            var faceBox = Box(face);
            var gap = faceBox.xMin - Box(panel).xMin;
            // UI Toolkit rounds each edge to a pixel, so equal widths can differ by one pixel.
            Assert.AreEqual(fold.width, Box(back).width, 1, where);
            Assert.AreEqual(fold.height, Box(back).height, 1, where);
            Assert.AreEqual(fold.center.y, Box(back).center.y, 1, where);
            Assert.AreEqual(gap, faceBox.yMin - Box(panel).yMin, 1, where);
            Assert.AreEqual(face.resolvedStyle.borderTopLeftRadius + gap, panel.resolvedStyle.borderTopLeftRadius, 1, where);
            Assert.Less(Box(back).xMax, Box(title).xMin, where);
            Assert.Less(Box(title).xMax, fold.xMin, where);
            CheckFit(_root.Q("designs-head"), where);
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
