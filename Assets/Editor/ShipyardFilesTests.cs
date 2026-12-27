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
    // Saved ships that do not open, and the copies that saves kept, in the list behind Open.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator ShipsThatDoNotOpenAreGreyAndSayWhy()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShips();
            var pebble = File.ReadAllBytes(CopyPath(3));
            var bench = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Press("open");
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "design-kept-1", "design-saved", "design-kept-2", "design-kept-3" }, Files(), "Good ships first");
            AssertFile("design-kept-1", "Pebble", "2026-12-03 14:05", null);
            AssertFile("design-saved", "Comet", null, "Needs a newer version");
            AssertFile("design-kept-2", "Tug <b>boat</b>", "2026-12-01 14:05", "Unknown part");
            AssertFile("design-kept-3", "2026-12-02", "14:05", "Damaged");
            Assert.AreEqual(1, Files().Select(name => Mathf.RoundToInt(_root.Q($"{name}-delete").worldBound.xMax)).Distinct().Count(), "One column of bins");
            foreach (var name in new[] { "design-saved", "design-kept-2", "design-kept-3" })
            {
                var row = _root.Q(name);
                Assert.IsFalse(row.enabledInHierarchy, $"{name} does not open");
                Assert.AreEqual(1, row.resolvedStyle.opacity, 0.01f, $"{name}: grey by its colours, still easy to read");
                Assert.AreEqual(TextAnchor.MiddleLeft, _root.Q($"{name}-note").resolvedStyle.unityTextAlign, $"{name}: in line with Mochi");
                AssertColour(PaletteTests.Named("locked-ink"), _root.Q($"{name}-name").resolvedStyle.color, name);
                Assert.AreEqual("triangle-alert", row.Q(className: "mark").resolvedStyle.backgroundImage.texture?.name, name);
                Tap(name);
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), $"{name}: the list stays");
                Assert.IsTrue(_root.Q($"{name}-delete").enabledInHierarchy, $"{name} can go");
            }
            Assert.AreEqual(bench, JsonUtility.ToJson(_yard.Draft.Blueprint));

            // A copy that reads again opens like an example, and stays when the design is saved.
            Assert.IsNull(_root.Q("design-kept-1").Q(className: "mark"));
            Press("design-kept-1");
            Assert.AreEqual("Pebble", _yard.Draft.Blueprint.Name);
            Press("save");
            Assert.AreEqual(KeptNotice, Status(), "The newer ship was in the way");
            CollectionAssert.AreEqual(pebble, File.ReadAllBytes(CopyPath(3)));
            Press("open");
            CollectionAssert.AreEqual(new[] { "design-saved", "design-kept-1", "design-kept-2", "design-kept-3", "design-kept-4" }, Files());
            Assert.IsNull(_root.Q("design-saved-delete"), "The only good save has no bin");
            Assert.AreEqual("Comet", _root.Q<Label>("design-kept-4-name").text);
        }

        // One that is in use still looks like a button, so its words lie on another ground than those of a broken one.
        [UnityTest, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator EveryRowIsEasyToReadAlsoOfAFileInUse()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShips();
            using (new FileStream(CopyPath(3), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Press("open");
                yield return null;
                yield return null;
                var busy = _root.Query<Label>(className: "design-note").Where(note => note.text == LocalizerHost.Current.Get("yard.notNow")).ToList();
                Assert.AreEqual(1, busy.Count);
                Assert.IsTrue(busy[0].enabledInHierarchy, "It may open a moment later");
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
                AssertColour(PaletteTests.Named("button"), PaletteTests.Face(busy[0].GetFirstAncestorOfType<Button>()), "A plain button");
                AssertColour(PaletteTests.Named("button-ink-quiet"), busy[0].resolvedStyle.color, "Quiet, but for this ground");
            }
        }

        [UnityTest]
        public IEnumerator DeletingAShipAsksFirstAndTakesOnlyThatOne()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShips();
            var all = Directory.GetFiles(_folder);
            var design = _root.Q("design");
            Press("open");
            yield return null;
            foreach (var cancel in new Action[] { () => Press("ask-cancel"), () => Key(KeyCode.Escape) })
            {
                Press("design-kept-2-delete");
                yield return null;
                Assert.IsTrue(Shown(_root.Q("ask")));
                Assert.AreEqual(1, PaletteTests.Face(_root.Q("ask-box")).a, 0.001f, "No row shows through the question");
                Assert.AreEqual("Delete Tug <b>boat</b>?", _root.Q<Label>("ask-question").text);
                Assert.IsFalse(_root.Q<Label>("ask-question").enableRichText, "The name is only ever text");
                Assert.AreEqual("2026-12-01 14:05\nA newer version of the game could still open it. You cannot undo this.",
                    _root.Q<Label>("ask-note").text);
                Assert.AreEqual("Delete", _root.Q<Button>("ask-yes").text);
                Assert.AreSame(_root.Q("ask-cancel"), _root.panel.focusController.focusedElement, "Enter keeps the ship");
                cancel();
                yield return null;
                Assert.IsFalse(Shown(_root.Q("ask")));
                Assert.IsTrue(design.ClassListContains("choosing"), "Back in the list");
                Assert.AreSame(_root.Q("design-kept-2-delete"), _root.panel.focusController.focusedElement);
                Assert.IsFalse(_root.Q("name-tip").ClassListContains("shown"), "The player just used it, so it is not named");
                CollectionAssert.AreEquivalent(all, Directory.GetFiles(_folder));
            }

            Press("design-kept-2-delete");
            Press("ask-yes");
            yield return null;
            yield return null;
            yield return null;
            CollectionAssert.AreEquivalent(all.Where(path => path != CopyPath(1)), Directory.GetFiles(_folder));
            Assert.IsTrue(design.ClassListContains("choosing"), "More may have to go");
            CollectionAssert.AreEqual(new[] { "design-kept-1", "design-saved", "design-kept-2" }, Files());
            Assert.AreSame(_root.Q("design-kept-2-delete"), _root.panel.focusController.focusedElement, "The row now in its place");
            Assert.IsFalse(_root.Q("name-tip").ClassListContains("shown"));
            _root.Q("design-mochi").Focus();
            yield return null;
            _root.Q("design-kept-2-delete").Focus();
            yield return null;
            Assert.IsTrue(_root.Q("name-tip").ClassListContains("shown"), "Keys that get there on their own are told what it does");

            // Nothing could open this one, so there is nothing to hope for.
            Press("design-kept-2-delete");
            Assert.AreEqual("You cannot undo this.", _root.Q<Label>("ask-note").text);
            Press("ask-yes");
            Press("design-saved-delete");
            Press("ask-yes");
            CollectionAssert.AreEqual(new[] { CopyPath(3) }, Directory.GetFiles(_folder));

            // The list and its question follow the language while they are open.
            File.WriteAllText(CopyPath(1), "damaged");
            Press("open");
            Press("design-kept-2-delete");
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                text.Use(text.Set.Find("de"));
                Assert.AreEqual("Beschädigt", _root.Q<Label>("design-kept-2-note").text);
                StringAssert.EndsWith(" löschen?", _root.Q<Label>("ask-question").text);
                Assert.AreEqual("Löschen", _root.Q<Button>("ask-yes").text);
            }
            finally
            {
                text.Use(text.Source);
            }
            Press("ask-yes");
            CollectionAssert.AreEqual(new[] { CopyPath(3) }, Directory.GetFiles(_folder));

            // Reset asks its own question again.
            Press("designs-cancel");
            Press("reset");
            Assert.AreEqual("Reset the design?", _root.Q<Label>("ask-question").text);
            Press("ask-yes");
            CollectionAssert.AreEqual(new[] { CopyPath(3) }, Directory.GetFiles(_folder));
        }

        [UnityTest]
        public IEnumerator CopiesWithOneNameAreToldApartByTheirTime()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var good = WriteDesign("Comet");
            for (var number = 1; number <= 4; number++)
            {
                // Two that open and two that do not.
                File.WriteAllText(CopyPath(number), number < 3 ? good : good.Replace("hold.standard", "hold.gone"));
                File.SetLastWriteTime(CopyPath(number), new DateTime(2026, 12, 24, 9, number, 30));
            }
            var culture = CultureInfo.CurrentCulture;
            try
            {
                // Its calendar is 543 years ahead.
                CultureInfo.CurrentCulture = new CultureInfo("th-TH");
                Press("open");
                for (var number = 1; number <= 4; number++)
                {
                    var time = $"2026-12-24 09:0{number}";
                    AssertFile($"design-kept-{number}", "Comet", time, number < 3 ? null : "Unknown part");
                    Press($"design-kept-{number}-delete");
                    Assert.AreEqual("Delete Comet?", _root.Q<Label>("ask-question").text);
                    StringAssert.StartsWith(time + "\n", _root.Q<Label>("ask-note").text);
                    Press("ask-cancel");
                }
                File.WriteAllText(_yard.DraftPath, "damaged");
                File.SetLastWriteTime(_yard.DraftPath, new DateTime(2026, 12, 24, 9, 5, 30));
                Press("open");
                AssertFile("design-saved", "2026-12-24", "09:05", "Damaged");
                Press("design-saved-delete");
                Assert.AreEqual("Delete 2026-12-24 09:05?", _root.Q<Label>("ask-question").text);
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
            WriteBrokenShips();
            foreach (var answer in new[] { "ask-cancel", "ask-yes" })
            {
                LoadMochi();
                Press("open");
                Press("design-kept-2-delete");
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

        // However many copies there are, and wherever the list has scrolled to.
        [UnityTest]
        public IEnumerator TheWayOutOfTheListStaysInSight()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            WriteBrokenShips();
            for (var number = 4; number <= 9; number++)
            {
                File.WriteAllText(CopyPath(number), "damaged");
            }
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
            for (var i = 0; i < names.Length; i++)
            {
                File.WriteAllText(CopyPath(i + 1), good.Replace("Comet", names[i]).Replace("hold.standard", "hold.gone"));
                File.SetLastWriteTime(CopyPath(i + 1), new DateTime(2026, 12, 24, 9, 5, 0));
            }
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("design");
                var question = _root.Q<Label>("ask-question");
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    Press("open");
                    var around = text.Format("yard.deleteAsk", "name", "|").Split('|');
                    for (var i = 0; i < names.Length; i++)
                    {
                        var where = $"{language.Code}: name {i + 1}";
                        Press($"design-kept-{i + 1}-delete");
                        yield return null;
                        yield return null;
                        var box = _root.Q("ask-box");
                        Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, box.worldBound), $"{where}: {box.worldBound}");
                        CheckFit(box, where);
                        CheckFingers(box, where);
                        StringAssert.StartsWith(around[0] + names[i][..8], question.text, where);
                        StringAssert.EndsWith("…" + around[1], question.text, where);
                        var line = question.MeasureTextSize("A", 0, VisualElement.MeasureMode.Undefined, 0,
                            VisualElement.MeasureMode.Undefined).y;
                        Assert.Less(question.layout.height, 2.5f * line, $"{where}: two lines at most");
                        StringAssert.StartsWith("2026-12-24 09:05\n", _root.Q<Label>("ask-note").text, where);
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
                Assert.AreEqual("Cannot be read right now", _root.Q<Label>("design-saved-note").text);
                Assert.IsTrue(_root.Q("design-saved").enabledInHierarchy, "It may open a moment later");
                Assert.IsNull(_root.Q("design-saved-delete"));
                Press("designs-cancel");
            }
            Press("save");
            Assert.AreEqual(KeptNotice, Status(), "The player never saw whose it is");
            CollectionAssert.AreEqual(old, File.ReadAllBytes(CopyPath(1)));

            Press("open");
            LogAssert.Expect(LogType.Warning, new Regex("Could not delete"));
            using (new FileStream(CopyPath(1), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Press("design-kept-1-delete");
                Press("ask-yes");
            }
            Assert.AreEqual("Could not delete the design", Status());
            Assert.IsFalse(_root.Q("design").ClassListContains("choosing"), "The message is in sight");
            Assert.IsTrue(File.Exists(CopyPath(1)));
        }

        [UnityTest]
        public IEnumerator ShipsThatDoNotOpenFitPhonesInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            WriteBrokenShips();
            try
            {
                foreach (var size in new[] { 100, 130 })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                    yield return Open("design");
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        var where = $"{language.Code} at {size}%";
                        Press("open");
                        yield return null;
                        yield return null;
                        yield return null;
                        var list = _root.Q("designs");
                        CheckFingers(list, where);
                        CheckTimes(list, where);
                        foreach (var fade in _root.Q("choices").Query(className: "fade").ToList())
                        {
                            Assert.AreEqual(8, fade.resolvedStyle.height, 0.5f, $"{where}: thin, so that the reasons stay clear of it");
                        }
                        var window = _root.Q<ScrollView>("choices").contentViewport;
                        foreach (var name in Files())
                        {
                            var (open, words) = (_root.Q(name), _root.Q(name).Q(className: "design-words"));
                            Assert.LessOrEqual(open.worldBound.xMax, window.worldBound.xMax + 0.5f, $"{where}: {name}");
                            Assert.LessOrEqual(words.layout.yMax, open.layout.height + 0.5f, $"{where}: the words of {name} leave its row");
                            Assert.LessOrEqual(_root.Q($"{name}-delete").worldBound.xMax, window.worldBound.xMax + 0.5f, $"{where}: {name}");
                            Assert.IsFalse(open.worldBound.Overlaps(_root.Q($"{name}-delete").worldBound), $"{where}: {name} under its bin");
                            _root.Q($"{name}-delete").Focus();
                            yield return null;
                            yield return null;
                            Assert.IsTrue(Inside(window.worldBound, _root.Q($"{name}-delete").worldBound), $"{where}: the bin of {name} in sight");
                        }
                        // The longest question: a name and a time.
                        Press("design-kept-2-delete");
                        yield return null;
                        yield return null;
                        CheckFit(_root.Q("ask-box"), where);
                        CheckFingers(_root.Q("ask-box"), where);
                        Press("ask-cancel");
                        Press("designs-cancel");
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

        // The player's file is from a newer version. The copies have an unknown part, are damaged, and read again.
        private void WriteBrokenShips()
        {
            var good = WriteDesign("Comet");
            File.WriteAllText(_yard.DraftPath, good.Replace("\"Version\":2", "\"Version\":3"));
            File.WriteAllText(CopyPath(1), good.Replace("Comet", "Tug <b>boat</b>").Replace("hold.standard", "hold.gone"));
            File.WriteAllText(CopyPath(2), "damaged");
            File.WriteAllText(CopyPath(3), good.Replace("Comet", "Pebble"));
            for (var number = 1; number <= 3; number++)
            {
                File.SetLastWriteTime(CopyPath(number), new DateTime(2026, 12, number, 14, 5, 0));
            }
        }

        // The time of every copy, and the date in place of a name, show in full.
        private static void CheckTimes(VisualElement list, string where)
        {
            var times = list.Query<Label>(className: "design-time").ToList();
            Assert.AreEqual(3, times.Count, where);
            foreach (var label in times.Append(list.Q<Label>("design-kept-3-name")))
            {
                var width = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0,
                    VisualElement.MeasureMode.Undefined).x;
                // Times may shrink from 13 to 11 points.
                Assert.LessOrEqual(width * (times.Contains(label) ? 11f / 13 : 1), label.contentRect.width + 1, $"{where}: '{label.text}'");
            }
        }

        private string CopyPath(int number)
        {
            return Path.Combine(_folder, $"draft.unreadable-{number}.json");
        }

        // The player's files in the list, from top to bottom.
        private string[] Files()
        {
            return _root.Q("design-files").Children().Select(row => row.Q<Button>().name).ToArray();
        }

        private void AssertFile(string row, string name, string time, string note)
        {
            Assert.AreEqual(name, _root.Q<Label>($"{row}-name").text);
            Assert.IsFalse(_root.Q<Label>($"{row}-name").enableRichText, $"{row}: only ever text");
            Assert.AreEqual(time, _root.Q<Label>($"{row}-time")?.text, name);
            Assert.AreEqual(note, _root.Q<Label>($"{row}-note")?.text, name);
        }
    }
}
