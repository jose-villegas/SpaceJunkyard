using System;
using System.Collections;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Shared.Localization;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Menu;
using SpaceJunkyard.Presentation.UI;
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
        public IEnumerator AFirstStartOnlyWaitsForWhatPlayNeeds(
            [Values] bool wayIn)
        {
            yield return new EnterPlayMode();
            yield return FreshStart(wayIn ? LoadingStep.WayIn : LoadingStep.SaveFile, LoadingEffect.Fails);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator AnUnansweredReadOnAFirstStartDoesNotHoldTheSign()
        {
            yield return new EnterPlayMode();
            yield return FreshStart(LoadingStep.SaveFile, LoadingEffect.Never);
            yield return new ExitPlayMode();
        }

        private static IEnumerator FreshStart(LoadingStep step, LoadingEffect effect)
        {
            var previous = Preferences.Store;
            Preferences.Store = new SessionPreferences();
            GameStore.UseFresh();
            var now = 0d;
            LoadingWork.Clock = () => now;
            LoadingSteps.Choose(LoadingStep.PartTables, LoadingEffect.Never);
            LoadingSteps.Choose(step, effect);
            try
            {
                var scene = SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return Until(() => scene.isDone);
                var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                var overlay = Object.FindAnyObjectByType<LoadingSign>().GetComponent<UIDocument>().rootVisualElement;
                var loading = overlay.Q("loading");
                var play = menu.Q<Button>("play");
                AssertFresh(menu);
                now = 0.5;
                yield return Until(() => loading.style.display.value == DisplayStyle.Flex);
                Assert.IsTrue(play.Q<WaitingDots>().Waiting);
                LoadingSteps.Choose(LoadingStep.PartTables, LoadingEffect.None);
                yield return Until(() => !play.Q<WaitingDots>().Waiting);
                now = 1.2;
                yield return Until(() => loading.Q<PanelBadge>().style.display.value == DisplayStyle.Flex);
                now += 5;
                yield return Until(() => overlay.style.display.value == DisplayStyle.None);
                AssertFresh(menu);
                SpaceJunkyardTests.Submit(play);
                if (step == LoadingStep.WayIn)
                {
                    yield return Until(() => menu.Q("play-reason").resolvedStyle.display == DisplayStyle.Flex);
                    Assert.AreEqual(SceneNames.Launcher, SceneManager.GetActiveScene().name);
                    AssertFresh(menu);
                    LoadingSteps.Choose(step, LoadingEffect.None);
                    SpaceJunkyardTests.Submit(play);
                }
                yield return Until(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard);
            }
            finally
            {
                LoadingSteps.ChooseAll(LoadingEffect.None);
                LoadingWork.Clock = () => Time.realtimeSinceStartupAsDouble;
                Preferences.Store = previous;
                GameStore.EndFresh();
                GameStore.Use(new MemoryBackend());
            }
        }

        private static void AssertFresh(VisualElement menu)
        {
            Assert.AreEqual("Play", menu.Q<Button>("play").text);
            Assert.IsFalse(menu.Q("home").ClassListContains("offered"));
            Assert.AreEqual(DisplayStyle.None, menu.Q("ask").resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator PhoneDotsHaveRoomForEveryLanguageAndTheSignScalesOnce()
        {
            yield return new EnterPlayMode();
            var previous = Preferences.Store;
            var beforeDpi = UiSize.Dpi;
            var beforeScale = UiSize.Scale;
            Preferences.Store = new SessionPreferences();
            GameStore.Use(new MemoryBackend());
            UiSize.Dpi = 320;
            UiSize.Scale = 0;
            UiSize.Choose(130);
            var now = 0d;
            LoadingWork.Clock = () => now;
            LoadingSteps.Choose(LoadingStep.SaveFile, LoadingEffect.Never);
            try
            {
                var scene = SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return Until(() => scene.isDone);
                var launcher = GameObject.Find("Launcher").GetComponent<UIDocument>();
                var overlay = Object.FindAnyObjectByType<LoadingSign>().GetComponent<UIDocument>();
                var text = (Localizer)LocalizerHost.Current;
                now = 0.5;
                yield return Until(() => overlay.rootVisualElement.Q("loading").style.display.value == DisplayStyle.Flex);
                now = 0.8;
                yield return CheckPhone(launcher, overlay, text, 130, 1280, 720, slim: true);
                text.Use(text.Source);
                yield return Capture("phone-scale-dots", overlay);
                yield return CheckPhone(launcher, overlay, text, 100, 1600, 900, slim: false);
                text.Use(text.Source);
                var later = Time.realtimeSinceStartupAsDouble + 11;
                launcher.GetComponent<Launcher>().Clock = () => later;
                yield return Until(() => !launcher.rootVisualElement.Q<Button>("play").Q<WaitingDots>().Waiting);
                yield return CheckPhone(launcher, overlay, text, 100, 1600, 900, slim: false, waiting: false);
                yield return CheckPhone(launcher, overlay, text, 130, 1280, 720, slim: true, waiting: false);
            }
            finally
            {
                LoadingSteps.ChooseAll(LoadingEffect.None);
                LoadingWork.Clock = () => Time.realtimeSinceStartupAsDouble;
                UiSize.Dpi = beforeDpi;
                UiSize.Scale = beforeScale;
                Preferences.Store = previous;
                UiSize.Choose(previous.GetInt("SpaceJunkyard.UiSize", 100));
            }
            yield return new ExitPlayMode();
        }

        private static IEnumerator CheckPhone(UIDocument launcher, UIDocument overlay, Localizer text,
            int scale, int width, int height, bool slim, bool waiting = true)
        {
            UiSize.Choose(scale);
            var target = RenderTexture.GetTemporary(width, height, 24);
            var before = (launcher.panelSettings.targetTexture, overlay.panelSettings.targetTexture);
            try
            {
                (launcher.panelSettings.targetTexture, overlay.panelSettings.targetTexture) = (target, target);
                var menu = launcher.rootVisualElement.Q("menu");
                var play = menu.Q<Button>("play");
                var dots = play.Q<WaitingDots>();
                yield return Until(() => menu.ClassListContains("compact") && menu.ClassListContains("slim") == slim);
                Assert.AreEqual(launcher.rootVisualElement.scaledPixelsPerPoint, overlay.rootVisualElement.scaledPixelsPerPoint, 0.01f);
                Assert.AreEqual(waiting, dots.Waiting);
                Assert.AreEqual("New game", play.text);
                Assert.AreEqual(18, play.resolvedStyle.fontSize, "New game keeps the same size with and without dots.");
                Assert.LessOrEqual(play.resolvedStyle.fontSize, menu.Q<Button>("continue").resolvedStyle.fontSize);
                if (!waiting)
                {
                    yield break;
                }
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    var area = play.contentRect;
                    var words = play.MeasureTextSize(play.text, area.width, VisualElement.MeasureMode.AtMost,
                        area.height, VisualElement.MeasureMode.Undefined);
                    Assert.LessOrEqual(dots.worldBound.xMax, play.LocalToWorld(area).xMin, language.Code);
                    Assert.LessOrEqual(words.y, area.height + 0.5f, language.Code);
                }
                var sign = overlay.rootVisualElement.Q("loading").Q<Label>();
                foreach (var title in menu.Q("title").Children())
                {
                    Assert.AreEqual(0, SafeArea.Overlap(sign.worldBound, title.worldBound),
                        $"{scale}% at {width} x {height}: {title.name}");
                }
            }
            finally
            {
                (launcher.panelSettings.targetTexture, overlay.panelSettings.targetTexture) = before;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator LoadingAndSavingShareTheCornerAndOnlySuccessGetsABadge()
        {
            yield return new EnterPlayMode();
            var previous = Preferences.Store;
            Preferences.Store = new SessionPreferences();
            GameStore.Use(new MemoryBackend());
            var now = 0d;
            var designFolder = Path.GetFullPath(Path.Combine("Library", $"StatusDesign-{Guid.NewGuid():N}"));
            LoadingWork.Clock = () => now;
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
                var savingWork = LoadingWork.Save(true, () => receipt.Task, answer => answer);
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
                draft.DraftPath = Path.Combine(designFolder, Path.GetFileName(draft.DraftPath));
                LoadingSteps.Choose(LoadingStep.Design, LoadingEffect.Never);
                var controls = yard.GetComponent<UIDocument>().rootVisualElement;
                SpaceJunkyardTests.Submit(controls.Q<Button>("save"));
                SpaceJunkyardTests.Submit(controls.Q<Button>("name-save"));
                yield return Until(() => LoadingWork.Saving.Pending > 0 && saving.style.display.value == DisplayStyle.Flex);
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
                LoadingWork.Clock = () => Time.realtimeSinceStartupAsDouble;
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
