using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // Design writes can outlive the yard.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TheSavingSignLetsPartsAndFilterTakeTaps()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            yield return Open("parts");
            var size = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var overlay = UnityEngine.Object.FindAnyObjectByType<LoadingSign>().GetComponent<UIDocument>();
            var previous = overlay.panelSettings.targetTexture;
            var receipt = new TaskCompletionSource<bool>();
            _leavePhone = () =>
            {
                receipt.TrySetResult(true);
                overlay.panelSettings.targetTexture = previous;
                LeavePhone(size);
            };
            _ = LoadingWork.Save(true, () => receipt.Task, answer => answer);

            UiSize.Choose(100);
            yield return UseScreen(1600, 900, 240);
            overlay.panelSettings.targetTexture = _screen;
            var sign = overlay.rootVisualElement;
            var glow = sign.Q("sign-glow");
            yield return Within(4, () => Shown(glow) && glow.resolvedStyle.opacity > 0.99f);
            foreach (var name in new[] { "parts-toggle", "parts-filter" })
            {
                var point = _root.Q<Button>(name).worldBound.center;
                Assert.IsTrue(glow.worldBound.Contains(point), $"{name} lies under the glow.");
                Assert.IsNull(sign.panel.Pick(point), $"{name} can be picked through the sign.");
            }

            TapButton("parts-toggle", 0);
            yield return Within(4, () => !IsOpen("parts"));
            TapButton("parts-toggle", 0);
            yield return Open("parts");
            TapButton("parts-filter", 0);
            yield return Within(4, () => Shown(_root.Q("filter-options")));
            Assert.IsTrue(LoadingWork.Saving.Pending > 0 && Shown(glow));
        }

        [UnityTest]
        public IEnumerator TheFlightReportsAFailedDesignOperationAfterTheYardCloses([Values] bool deleting)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Kept design");
            var path = _yard.DraftPath;
            if (deleting)
            {
                File.WriteAllText(path, "damaged");
            }
            var before = File.ReadAllBytes(path);
            var worker = new TaskCompletionSource<DesignResult>();
            DesignWrites.Worker = _ => worker.Task;
            try
            {
                if (deleting)
                {
                    var catalog = ShipBlueprintTests.Catalog();
                    _ = DesignWrites.Delete(new DesignLibrary(_folder, catalog), ShipFile.Find(path, catalog));
                }
                else
                {
                    SaveShip();
                }
                Assert.IsTrue(DesignWrites.Pending);
                var scene = SceneManager.LoadSceneAsync(SceneNames.SampleScene);
                yield return Within(4, () => scene.isDone);
                Assert.IsTrue(_yard == null);
                var flight = UnityEngine.Object.FindAnyObjectByType<SalvageHud>().GetComponent<UIDocument>().rootVisualElement;
                var action = deleting ? "delete" : "save";
                LogAssert.Expect(LogType.Warning, new Regex($"Could not {action} the draft"));
                worker.SetResult(new DesignResult(DesignFault.WriteFailed));
                yield return Within(4, () => flight.Q("screen-toast")?.Q<Label>(className: "words")?.text == $"Could not {action} the design");
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            }
            finally
            {
                worker.TrySetResult(new DesignResult(DesignFault.WriteFailed));
                DesignWrites.Worker = work => Task.FromResult(work());
            }
        }

        [UnityTest]
        public IEnumerator DesignWritesAndAStaleDeleteReachTheDiskInTapOrder()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var path = _yard.DraftPath;
            var catalog = ShipBlueprintTests.Catalog();
            var library = new DesignLibrary(_folder, catalog);
            WriteDesign("Before");
            var stale = ShipFile.Find(path, catalog);
            var gates = new[] { NewGate(), NewGate(), NewGate(), NewGate() };
            var written = 0;
            DesignWrites.Worker = async work =>
            {
                var index = Interlocked.Increment(ref written) - 1;
                return await gates[index].Task.ConfigureAwait(false) ? work() : new DesignResult(DesignFault.WriteFailed);
            };
            try
            {
                // Fewer parts with each save, which keeps the name.
                var design = ShipBlueprintTests.Mochi();
                var most = design.Parts.Count;
                design.Parts.RemoveAt(most - 1);
                var first = DesignWrites.Save(library, path, design, false);
                design.Parts.RemoveAt(most - 2);
                var second = DesignWrites.Save(library, path, design, false);
                var delete = DesignWrites.Delete(library, stale);
                design.Parts.RemoveAt(most - 3);
                var last = DesignWrites.Save(library, path, design, false);
                Assert.AreEqual(("Before", most), Stored(path));

                gates[0].SetResult(true);
                yield return Within(4, () => first.IsCompleted);
                Assert.AreEqual(DesignFault.None, first.Result.Fault);
                Assert.AreEqual(("Before", most - 1), Stored(path));
                Assert.IsFalse(second.IsCompleted);

                gates[1].SetResult(true);
                yield return Within(4, () => second.IsCompleted);
                Assert.AreEqual(DesignFault.None, second.Result.Fault);
                Assert.AreEqual(("Before", most - 2), Stored(path));
                Assert.IsFalse(delete.IsCompleted);

                LogAssert.Expect(LogType.Warning, new Regex("Could not delete the draft"));
                gates[2].SetResult(true);
                yield return Within(4, () => delete.IsCompleted);
                Assert.AreEqual(DesignFault.Changed, delete.Result.Fault);
                Assert.AreEqual(("Before", most - 2), Stored(path), "A delete may not remove the design that took its place.");
                Assert.IsFalse(last.IsCompleted);

                LogAssert.Expect(LogType.Warning, new Regex("Could not save the draft"));
                gates[3].SetResult(false);
                yield return Within(4, () => last.IsCompleted);
                Assert.AreEqual(DesignFault.WriteFailed, last.Result.Fault);
                Assert.IsFalse(DesignWrites.Pending);
                Assert.AreEqual(("Before", most - 2), Stored(path));
            }
            finally
            {
                foreach (var gate in gates)
                {
                    gate.TrySetResult(false);
                }
                DesignWrites.Worker = work => Task.FromResult(work());
            }

            static TaskCompletionSource<bool> NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        [UnityTest]
        public IEnumerator OpeningImmediatelyAfterSaveReadsTheEditedShip()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            OpenSaved();
            Tap("tank.standard");
            var edited = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var release = HoldDesignWrites();
            try
            {
                SaveShip();
                Press("open");
                yield return null;
                Assert.IsNull(_root.Q("design-saved"), "The old ship must not be offered while Save is writing");
                release.SetResult(true);
                yield return Within(4, () => _root.Q("design-saved") != null);
                Press("design-saved");
                Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint));
                OpenSaved();
                Assert.AreEqual(edited, JsonUtility.ToJson(_yard.Draft.Blueprint), "As the file has it");
            }
            finally
            {
                ResumeDesignWrites(release);
            }
        }

        private static TaskCompletionSource<bool> HoldDesignWrites()
        {
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            DesignWrites.Worker = async work =>
            {
                await release.Task.ConfigureAwait(false);
                return work();
            };
            return release;
        }

        private static void ResumeDesignWrites(TaskCompletionSource<bool> release)
        {
            release.TrySetResult(true);
            DesignWrites.Worker = work => Task.FromResult(work());
        }

        [UnityTest]
        public IEnumerator DeletingAPendingSaveLeavesTheBenchAndLetsItBeSavedAgain()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            OpenSaved();
            var bench = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var path = _yard.DraftPath;
            Press("open");
            var release = HoldDesignWrites();
            try
            {
                var library = new DesignLibrary(_folder, ShipBlueprintTests.Catalog());
                var other = ShipBlueprintTests.Mochi();
                other.Name = "Other";
                var writing = DesignWrites.Save(library, library.NewPath(), other, true);
                Press("design-saved-delete");
                Assert.AreEqual("Delete Comet?", _root.Q<Label>("ask-question").text);
                Assert.AreEqual("The ship stays on the bench.", _root.Q<Label>("ask-note").text);
                yield return Seconds(Question.SettleSeconds);
                Press("ask-yes");
                Assert.IsTrue(File.Exists(path), "Delete waits for the earlier write");
                var late = DesignWrites.Save(library, path, _yard.Draft.Blueprint, false);
                LogAssert.Expect(LogType.Warning, new Regex("Could not save the draft"));
                release.SetResult(true);
                yield return Within(4, () => !DesignWrites.Pending);
                Assert.AreEqual(DesignFault.None, writing.Result.Fault);
                Assert.AreEqual(DesignFault.Changed, late.Result.Fault);
                Assert.IsFalse(File.Exists(path), "The later delete wins on disk");
                Assert.AreEqual("Other", library.List()[0].Name);
                Assert.AreEqual(bench, JsonUtility.ToJson(_yard.Draft.Blueprint));
            }
            finally
            {
                ResumeDesignWrites(release);
            }
            Press("designs-close");
            SaveShip();
            yield return DesignStored();
        }

        [UnityTest]
        public IEnumerator ANewPlaySessionDoesNotInheritAnUnansweredDesignReceipt()
        {
            var enabled = EditorSettings.enterPlayModeOptionsEnabled;
            var options = EditorSettings.enterPlayModeOptions;
            var folder = Path.GetFullPath(Path.Combine("Library", $"DesignSession-{Guid.NewGuid():N}"));
            var path = Path.Combine(folder, "session.json");
            try
            {
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                yield return new EnterPlayMode(expectDomainReload: false);
                LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.Never);
                var library = new DesignLibrary(folder, ShipBlueprintTests.Catalog());
                var previous = DesignWrites.Save(library, path, ShipBlueprintTests.Mochi(), true, propose: true);
                yield return Within(4, () => !DesignWrites.Writing && File.Exists(path));
                Assert.IsTrue(DesignWrites.Pending);
                Assert.IsFalse(previous.IsCompleted);
                yield return new ExitPlayMode();

                File.WriteAllText(path, "damaged between sessions");
                yield return new EnterPlayMode(expectDomainReload: false);
                Assert.IsFalse(DesignWrites.Pending);
                Assert.AreEqual(ShipFault.Damaged, ShipFile.Find(path, ShipBlueprintTests.Catalog()).Fault);
                LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.None);
                yield return new ExitPlayMode();
            }
            finally
            {
                EditorSettings.enterPlayModeOptionsEnabled = enabled;
                EditorSettings.enterPlayModeOptions = options;
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [UnityTest]
        public IEnumerator AnInterruptedSaveIsNeverOffered()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            File.Move(_yard.DraftPath, _yard.DraftPath + ".tmp");
            Press("open");
            Assert.IsNull(_root.Q("design-saved"));
            Assert.IsEmpty(Directory.GetFiles(_folder));
        }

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
                Press("open");
                Assert.IsNull(_root.Q("design-saved"));
                Press("designs-close");
            }
            CollectionAssert.AreEqual(old, File.ReadAllBytes(draft));
            Press("open");
            Assert.IsFalse(File.Exists(draft));
        }

        [UnityTest]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public IEnumerator AShipThatDidNotOpenStaysIfItReadsAgain()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteDesign("Comet");
            var path = _yard.DraftPath;
            var old = File.ReadAllBytes(path);
            FailToOpen();
            Tap("tank.standard");
            SaveShip();
            yield return DesignStored();
            CollectionAssert.AreEqual(old, File.ReadAllBytes(path));
            Assert.AreNotEqual(path, _yard.DraftPath);
            OpenSaved();
            Assert.AreEqual(path, _yard.DraftPath);
            SaveShip();
            yield return DesignStored();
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
            Assert.IsTrue(LoadingWork.Saving.Visible, "A player save always has a sign.");
            yield return Within(4, () => !DesignWrites.Pending);
            Assert.IsTrue(ShipBlueprintFile.TryLoad(_yard.DraftPath, ShipBlueprintTests.Catalog(), out var saved, out var error), error);
            Assert.AreEqual(JsonUtility.ToJson(_yard.Draft.Blueprint), JsonUtility.ToJson(saved));
        }

        // Another program holds the file while the player opens it, and lets go right after.
        private void FailToOpen()
        {
            Press("open");
            using (new FileStream(_yard.DraftPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                LogAssert.Expect(LogType.Warning, new Regex("Could not open the draft"));
                Press("design-saved");
            }
            Assert.AreEqual("Could not open the design", Toast());
            Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), "The list stays, to choose another");
            Press("designs-close");
        }
    }
}
