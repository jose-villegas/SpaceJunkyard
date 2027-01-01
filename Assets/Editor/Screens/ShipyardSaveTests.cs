using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The one saved design, when its file is not as the last save left it.
    public partial class ShipyardTests
    {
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

        // Writing the next one would destroy the ship of a save that was cut short.
        [UnityTest, UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator AnInterruptedSaveInUseIsNotWrittenOver()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            var draft = _yard.DraftPath + ".tmp";
            File.Move(_yard.DraftPath, draft);
            var old = File.ReadAllBytes(draft);
            // Others may write the file, but not move it.
            using (new FileStream(draft, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                LogAssert.Expect(LogType.Warning, new Regex("Could not finish the last save"));
                LogAssert.Expect(LogType.Warning, new Regex("Could not finish the last save"));
                Press("save");
                Assert.AreEqual("Could not save the design", Status());
                Press("designs-cancel");
            }
            CollectionAssert.AreEqual(old, File.ReadAllBytes(draft));
            Press("save");
            Assert.AreEqual("Could not save the design", Status(), "The player has not seen it yet");
            CollectionAssert.AreEqual(old, File.ReadAllBytes(_yard.DraftPath));
            Assert.AreEqual("Comet", _root.Q<Label>("design-saved-name").text);
        }

        [UnityTest]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator AShipThatDidNotOpenStaysIfItReadsAgain()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            var old = File.ReadAllBytes(_yard.DraftPath);
            FailToOpen();
            Tap("tank.standard");
            Press("save");
            Assert.AreEqual("Could not save the design", Status());
            CollectionAssert.AreEqual(old, File.ReadAllBytes(_yard.DraftPath));
            Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), "The list shows what is in the way");
            Press("designs-cancel");
            Press("save");
            yield return DesignStored();

            // Opened in the end.
            FailToOpen();
            OpenSaved();
            Press("save");
            yield return DesignStored();

            // It turns out to be broken, so nothing is lost.
            FailToOpen();
            File.WriteAllText(_yard.DraftPath, "damaged");
            Press("save");
            yield return DesignStored();
            CollectionAssert.AreEqual(new[] { _yard.DraftPath }, Directory.GetFiles(_folder));
        }

        // A test that says nowhere where designs go must not find or change those of the person at this machine.
        [UnityTest]
        public IEnumerator ATestRunKeepsOffThePlayersOwnDesign()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return SpaceJunkyardTests.AwaitChange(() => GameObject.Find("Shipyard") != null);
            var path = GameObject.Find("Shipyard").GetComponent<Shipyard>().DraftPath;
            StringAssert.DoesNotStartWith(Path.GetFullPath(Application.persistentDataPath), Path.GetFullPath(path));
            Assert.IsNull(ShipFile.Find(path, ShipBlueprintTests.Catalog()));
            Assert.IsFalse(ShipBlueprintFile.TrySave(path, ShipBlueprintTests.Mochi(), ShipBlueprintTests.Catalog(), out var error));
            Assert.IsNotEmpty(error);
        }

        // Puts a design in the player's file and returns it as text.
        private string WriteDesign(string name)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = name;
            Assert.IsTrue(ShipBlueprintFile.TrySave(_yard.DraftPath, ship, ShipBlueprintTests.Catalog(), out var error), error);
            return JsonUtility.ToJson(ship);
        }

        private IEnumerator DesignStored()
        {
            Assert.IsTrue(LoadingSign.SavingShown, "A player save always has a sign.");
            yield return Within(4, () => !DesignWrites.Find(_yard.DraftPath, out _, out _));
            Assert.IsTrue(ShipBlueprintFile.TryLoad(_yard.DraftPath, ShipBlueprintTests.Catalog(), out var saved, out var error), error);
            Assert.AreEqual(JsonUtility.ToJson(_yard.Draft.Blueprint), JsonUtility.ToJson(saved));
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
