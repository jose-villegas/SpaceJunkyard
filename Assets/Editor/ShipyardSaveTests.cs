using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The one saved design, when its file is not as the last save left it.
    public partial class ShipyardTests
    {
        private const string KeptNotice = "Design saved. The old file was kept";

        [UnityTest]
        public IEnumerator AnInterruptedSaveIsFoundInTheList()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var ship = WriteDesign("Comet");
            File.Move(_yard.DraftPath, _yard.DraftPath + ".tmp");
            Press("open");
            Assert.AreEqual(DisplayStyle.Flex, _root.Q("design-saved").resolvedStyle.display);
            Assert.AreEqual("Comet", _root.Q<Label>("design-saved-name").text);
            Press("design-saved");
            Assert.AreEqual(ship, JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        [UnityTest]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator AShipThatDidNotOpenIsKeptEvenIfItReadsAgain()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            var old = File.ReadAllBytes(_yard.DraftPath);
            FailToOpen();
            LoadMochi();
            Press("save");
            Assert.AreEqual(KeptNotice, Status());
            var kept = Path.Combine(_folder, "draft.unreadable-1.json");
            CollectionAssert.AreEqual(old, File.ReadAllBytes(kept));
            Press("save");
            Assert.AreEqual("Design saved", Status(), "The file is this yard's own again");

            // Seen in the end, so there is nothing to keep it from.
            FailToOpen();
            Press("open");
            Press("design-saved");
            Press("save");
            Assert.AreEqual("Design saved", Status());

            // A save that fails has not replaced it yet.
            FailToOpen();
            Directory.CreateDirectory(_yard.DraftPath + ".tmp");
            LogAssert.Expect(LogType.Warning, new Regex("Could not save the draft"));
            Press("save");
            Assert.AreEqual("Could not save the design", Status());
            Directory.Delete(_yard.DraftPath + ".tmp");
            Press("save");
            Assert.AreEqual(KeptNotice, Status());
            Assert.AreEqual(3, Directory.GetFiles(_folder).Length);
        }

        [UnityTest]
        public IEnumerator TheKeptFileIsToldInSightOnASmallPhone()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("design");
                Directory.CreateDirectory(_folder);
                File.WriteAllText(_yard.DraftPath, "damaged");
                var details = _root.Q<ScrollView>("details");
                var status = _root.Q("status");
                details.ScrollTo(_root.Q("save"));
                yield return null;
                yield return null;
                Press("save");
                yield return null;
                yield return null;
                yield return null;
                Assert.AreEqual(KeptNotice, Status());
                var view = details.contentViewport.worldBound;
                Assert.IsTrue(status.worldBound.yMin >= view.yMin - 0.5f && status.worldBound.yMax <= view.yMax + 0.5f,
                    $"The notice at {status.worldBound} is out of sight of {view}");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // Puts a design in the player's file and returns it as text.
        private string WriteDesign(string name)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = name;
            Assert.IsTrue(ShipBlueprintFile.TrySave(_yard.DraftPath, ship, ShipBlueprintTests.Catalog(), out _, out var error), error);
            return JsonUtility.ToJson(ship);
        }

        // Another program holds the file while the player opens it, and lets go right after.
        private void FailToOpen()
        {
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                LogAssert.Expect(LogType.Warning, new Regex("Could not open the draft"));
                Press("open");
                Press("design-saved");
            }
            Assert.AreEqual("Could not open the design", Status());
        }
    }
}
