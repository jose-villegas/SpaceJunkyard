using System.Collections;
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
            AssertFile("design-kept-1", "Pebble", File.GetLastWriteTime(CopyPath(3)).ToString("yyyy-MM-dd"));
            AssertFile("design-saved", "Comet", "Needs a newer version");
            AssertFile("design-kept-2", "Tug <b>boat</b>", "Unknown part");
            AssertFile("design-kept-3", File.GetLastWriteTime(CopyPath(2)).ToString("yyyy-MM-dd"), "Damaged");
            foreach (var name in new[] { "design-saved", "design-kept-2", "design-kept-3" })
            {
                var row = _root.Q(name);
                Assert.IsFalse(row.enabledInHierarchy, $"{name} does not open");
                Assert.AreEqual(1, row.resolvedStyle.opacity, 0.01f, $"{name}: grey by its colours, still easy to read");
                Assert.AreEqual(TextAnchor.MiddleLeft, _root.Q($"{name}-note").resolvedStyle.unityTextAlign, $"{name}: in line with Mochi");
                AssertColour(new Color32(179, 187, 216, 255), _root.Q($"{name}-name").resolvedStyle.color, name);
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
            foreach (var cancel in new System.Action[] { () => Press("ask-cancel"), () => Key(KeyCode.Escape) })
            {
                Press("design-kept-2-delete");
                yield return null;
                Assert.IsTrue(Shown(_root.Q("ask")));
                Assert.AreEqual(1, _root.Q("ask-box").resolvedStyle.backgroundColor.a, 0.001f, "No row shows through the question");
                Assert.AreEqual("Delete Tug <b>boat</b>?", _root.Q<Label>("ask-question").text);
                Assert.IsFalse(_root.Q<Label>("ask-question").enableRichText, "The name is only ever text");
                Assert.AreEqual("A newer version of the game could still open it. You cannot undo this.", _root.Q<Label>("ask-note").text);
                Assert.AreEqual("Delete", _root.Q<Button>("ask-reset").text);
                Assert.AreSame(_root.Q("ask-cancel"), _root.panel.focusController.focusedElement, "Enter keeps the ship");
                cancel();
                yield return null;
                Assert.IsFalse(Shown(_root.Q("ask")));
                Assert.IsTrue(design.ClassListContains("choosing"), "Back in the list");
                Assert.AreSame(_root.Q("design-kept-2-delete"), _root.panel.focusController.focusedElement);
                CollectionAssert.AreEquivalent(all, Directory.GetFiles(_folder));
            }

            Press("design-kept-2-delete");
            Press("ask-reset");
            yield return null;
            yield return null;
            yield return null;
            CollectionAssert.AreEquivalent(all.Where(path => path != CopyPath(1)), Directory.GetFiles(_folder));
            Assert.IsTrue(design.ClassListContains("choosing"), "More may have to go");
            CollectionAssert.AreEqual(new[] { "design-kept-1", "design-saved", "design-kept-2" }, Files());
            Assert.AreSame(_root.Q("design-kept-2-delete"), _root.panel.focusController.focusedElement, "The row now in its place");

            // Nothing could open this one, so there is nothing to hope for.
            Press("design-kept-2-delete");
            Assert.AreEqual("You cannot undo this.", _root.Q<Label>("ask-note").text);
            Press("ask-reset");
            Press("design-saved-delete");
            Press("ask-reset");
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
                Assert.AreEqual("Löschen", _root.Q<Button>("ask-reset").text);
            }
            finally
            {
                text.Use(text.Source);
            }
            Press("ask-reset");
            CollectionAssert.AreEqual(new[] { CopyPath(3) }, Directory.GetFiles(_folder));

            // Reset asks its own question again.
            Press("designs-cancel");
            Press("reset");
            Assert.AreEqual("Reset the design?", _root.Q<Label>("ask-question").text);
            Press("ask-reset");
            CollectionAssert.AreEqual(new[] { CopyPath(3) }, Directory.GetFiles(_folder));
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
                Press("ask-reset");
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
                        Press("design-saved-delete");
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

        private void AssertFile(string row, string name, string note)
        {
            Assert.AreEqual(name, _root.Q<Label>($"{row}-name").text);
            Assert.IsFalse(_root.Q<Label>($"{row}-name").enableRichText, $"{row}: only ever text");
            Assert.AreEqual(note, _root.Q<Label>($"{row}-note").text, name);
        }
    }
}
