using System;
using System.Collections;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Menu
{
    public class LoadingSignTests
    {
        private const string LoadingSeen = "sign.loading.seen";
        private const string SavingSeen = "sign.saving.seen";

        [UnityTest]
        public IEnumerator LoadingAndSavingShareTheCornerAndOnlySuccessGetsABadge()
        {
            yield return new EnterPlayMode();
            var previous = Preferences.Store;
            Preferences.Store = new SessionPreferences();
            GameStore.Use(new MemoryBackend());
            var now = 0d;
            var designFolder = Path.GetFullPath(Path.Combine("Library", $"StatusDesign-{Guid.NewGuid():N}"));
            LoadingSign.Clock = () => now;
            LoadingSteps.Choose(LoadingStep.SaveFile, LoadingEffect.Never);
            try
            {
                var scene = SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return Until(() => scene.isDone);
                var overlay = Object.FindAnyObjectByType<LoadingSign>().GetComponent<UIDocument>();
                var root = overlay.rootVisualElement;
                var loading = root.Q("loading");
                var saving = root.Q("saving");
                Assert.AreEqual(DisplayStyle.None, root.style.display.value, "Short loading stays quiet.");

                now = 0.5;
                yield return Until(() => loading.style.display.value == DisplayStyle.Flex);
                now = 0.8;
                yield return Capture("loading-and-button-dots", overlay);
                Assert.AreEqual("Loading", loading.Q<Label>().text);
                Assert.AreEqual(PickingMode.Ignore, root.pickingMode);
                Assert.AreEqual(DisplayStyle.None, loading.Q<PanelBadge>().style.display.value);
                Assert.IsTrue(GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement
                    .Q<Button>("continue").Q<WaitingDots>().Waiting);

                var receipt = new System.Threading.Tasks.TaskCompletionSource<bool>();
                var savingWork = LoadingSign.Save(true, () => receipt.Task, answer => answer);
                yield return Until(() => saving.style.display.value == DisplayStyle.Flex);
                now = 1.1;
                yield return Capture("one-corner-for-both", overlay);
                Assert.AreEqual("Saving", saving.Q<Label>().text);
                Assert.AreEqual(24, loading.style.top.value.value);
                receipt.SetResult(false);
                yield return Until(() => savingWork.IsCompleted);
                yield return null;
                now = 1.4;
                yield return Until(() => saving.style.display.value == DisplayStyle.None);
                Assert.IsFalse(Preferences.Store.Has(SavingSeen), "A failed sign that left early repeats the word.");
                Assert.AreEqual(DisplayStyle.None, saving.Q<PanelBadge>().style.display.value);

                LoadingSteps.Choose(LoadingStep.SaveFile, LoadingEffect.None);
                var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                yield return Until(() => !menu.Q<Button>("play").Q<WaitingDots>().Waiting);
                SpaceJunkyardTests.Submit(menu.Q<Button>("play"));
                yield return Until(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
                Assert.AreSame(overlay, Object.FindAnyObjectByType<LoadingSign>().GetComponent<UIDocument>());
                now = 2.1;
                yield return Until(() => loading.Q<PanelBadge>().style.display.value == DisplayStyle.Flex);
                now = 2.5;
                yield return Capture("loading-check-in-the-yard", overlay);
                now = 3.5;
                yield return Until(() => Preferences.Store.Has(LoadingSeen));

                var yard = GameObject.Find("Shipyard");
                var draft = yard.GetComponent<Shipyard>();
                draft.DraftPath = Path.Combine(designFolder, "draft.json");
                LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.Never);
                SpaceJunkyardTests.Submit(yard.GetComponent<UIDocument>().rootVisualElement.Q<Button>("save"));
                yield return Until(() => LoadingSign.SavingNow && saving.style.display.value == DisplayStyle.Flex);
                now = 4.8;
                yield return Until(() => loading.style.display.value == DisplayStyle.None);
                now = 5.1;
                yield return Capture("saving-a-design", overlay);
                Assert.AreEqual(DisplayStyle.None, saving.Q<PanelBadge>().style.display.value);
                LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.None);
                yield return Until(() => saving.Q<PanelBadge>().style.display.value == DisplayStyle.Flex);
                Assert.IsTrue(File.Exists(draft.DraftPath), "The badge confirms a stored design.");
                now = 5.5;
                yield return Capture("saving-check-in-the-yard", overlay);
                Assert.AreEqual(0, root.Q<WaitingDots>().resolvedStyle.opacity, 0.01f, "The dots have left the check on its own.");
            }
            finally
            {
                LoadingSteps.ChooseAll(LoadingEffect.None);
                LoadingSign.Clock = () => Time.realtimeSinceStartupAsDouble;
                Preferences.Store = previous;
                GameStore.Flush();
                if (Directory.Exists(designFolder))
                {
                    Directory.Delete(designFolder, true);
                }
            }
            yield return new ExitPlayMode();
        }

        private static WaitUntil Until(Func<bool> done, [CallerLineNumber] int line = 0) =>
            new(done, TimeSpan.FromSeconds(4), () => Assert.Fail($"The loading sign or scene did not reach the state at line {line}."));

        private static IEnumerator Capture(string name, UIDocument overlay)
        {
            const int width = 1280;
            const int height = 720;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var scene = SceneManager.GetActiveScene();
            var camera = Camera.main;
            var panel = Array.Find(Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude),
                item => item.gameObject.scene == scene && item.panelSettings != null).panelSettings;
            var before = (camera.targetTexture, panel.targetTexture, overlay.panelSettings.targetTexture);
            var active = RenderTexture.active;
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                (camera.targetTexture, panel.targetTexture, overlay.panelSettings.targetTexture) = (target, target, target);
                yield return null;
                yield return null;
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                var output = Path.Combine("Library", "LoadingSignPictures");
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output, name + ".png"), picture.EncodeToPNG());
                TestContext.WriteLine($"Captured {name}.");
            }
            finally
            {
                (camera.targetTexture, panel.targetTexture, overlay.panelSettings.targetTexture) = before;
                RenderTexture.active = active;
                Object.Destroy(picture);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
