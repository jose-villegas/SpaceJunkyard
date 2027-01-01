using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Baiyuandian;
using Shared.Persistence;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Crowd;
using SpaceJunkyard.Presentation.Menu;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Menu
{
    public class GameOpeningTests
    {
        private const string Studio = "Packages/com.sharedkit.baiyuandian/Runtime/Studio.unity";

        [Test]
        public void BuildStartsWithStudioThenKeepsTheGameScenesInOrder()
        {
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path);
            CollectionAssert.AreEqual(new[]
            {
                Studio,
                $"Assets/Scenes/{SceneNames.Launcher}.unity",
                $"Assets/Scenes/{SceneNames.Shipyard}.unity",
                $"Assets/Scenes/{SceneNames.SampleScene}.unity"
            }, scenes);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(Studio));
        }

        [Test]
        public void TheBackdropFadesBehindTheMenuAndThenStopsDrawing()
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Launcher.uxml").CloneTree();
            var veil = root.Q("launcher-backdrop");
            Assert.Less(root.IndexOf(veil), root.IndexOf(root.Q("menu")));
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = false;
                var sky = new Color(0.025f, 0.039f, 0.12f);
                var reveal = new BackdropReveal(veil, sky);
                Assert.AreEqual(PickingMode.Ignore, veil.pickingMode);
                Assert.AreEqual(sky, veil.style.backgroundColor.value);
                Assert.AreEqual(DisplayStyle.None, veil.style.display.value);

                reveal.Reveal();
                Assert.AreEqual(1, veil.style.opacity.value);
                Assert.AreEqual(DisplayStyle.Flex, veil.style.display.value);
                reveal.Step(GlideValue.LongestFrame);
                Assert.That(veil.style.opacity.value, Is.InRange(0.01f, 0.99f));
                for (var elapsed = 0f; elapsed <= UiMotion.Long; elapsed += GlideValue.LongestFrame)
                {
                    reveal.Step(GlideValue.LongestFrame);
                }
                Assert.AreEqual(DisplayStyle.None, veil.style.display.value);

                UiMotion.Reduced = true;
                reveal.Reveal();
                Assert.AreEqual(DisplayStyle.None, veil.style.display.value, "The backdrop appears at once in reduced motion.");
            }
            finally
            {
                UiMotion.Reduced = reduced;
            }
        }

        [UnityTest]
        public IEnumerator CrowdStartupInitializesOnceAndLoadsFlightWithoutLauncher()
        {
            var startScene = EditorSceneManager.playModeStartScene;
            var optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            var options = EditorSettings.enterPlayModeOptions;
            var readBook = GameSound.ReadBook;
            var crowdArgument = CrowdFlight.EditorStartupArgument;
            var preferences = Preferences.Store;
            var placesField = typeof(PartLibrary).GetField("_places", BindingFlags.Static | BindingFlags.NonPublic);
            var previousPlaces = placesField.GetValue(null);
            var emptyPlaces = new Dictionary<string, ushort>();
            var loads = new List<string>();
            var bookReads = 0;
            var readyBeforeFlight = false;
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                loads.Add(scene.name);
                if (scene.path == Studio)
                {
                    readyBeforeFlight = bookReads == 1 && GameSound.Player != null
                        && PartLibrary.TryFind("tank.standard", out _) && UiSize.Percent == 100;
                }
            }

            try
            {
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Studio);
                CrowdFlight.EditorStartupArgument = JsonUtility.ToJson(
                    new CrowdSpec { Ships = 1, Stations = 1, Pieces = 1, Seed = 47 });
                SceneManager.sceneLoaded += Loaded;
                UiSize.Choose(130);
                placesField.SetValue(null, emptyPlaces);
                GameSound.ReadBook = () =>
                {
                    bookReads++;
                    return readBook();
                };

                yield return new EnterPlayMode(expectDomainReload: false);
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.SampleScene,
                    TimeSpan.FromSeconds(30), () => Assert.Fail("Crowd startup did not open flight directly."));
                yield return null;
                Assert.IsTrue(readyBeforeFlight, "Sound, parts and UI scaling must be ready before loading flight.");
                Assert.AreEqual(1, bookReads, "The game must initialize only once.");
                CollectionAssert.DoesNotContain(loads, SceneNames.Launcher);
                yield return new ExitPlayMode();
            }
            finally
            {
                SceneManager.sceneLoaded -= Loaded;
                GameSound.ReadBook = readBook;
                CrowdFlight.EditorStartupArgument = crowdArgument;
                Preferences.Store = preferences;
                GameStore.Use(new MemoryBackend());
                if (ReferenceEquals(placesField.GetValue(null), emptyPlaces))
                {
                    placesField.SetValue(null, previousPlaces);
                }
                EditorSceneManager.playModeStartScene = startScene;
                EditorSettings.enterPlayModeOptions = options;
                EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
            }
        }

        [UnityTest]
        public IEnumerator StudioHandoffOpensWorkingLauncherWhenTheSoundBookFails()
        {
            var startScene = EditorSceneManager.playModeStartScene;
            var optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            var options = EditorSettings.enterPlayModeOptions;
            var readBook = GameSound.ReadBook;
            var preview = BaiyuandianIntro.EditorPreview;
            var placesField = typeof(PartLibrary).GetField("_places", BindingFlags.Static | BindingFlags.NonPublic);
            var previousPlaces = placesField.GetValue(null);
            var emptyPlaces = new Dictionary<string, ushort>();
            var partsBeforeMenu = true;
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                if (scene.name == SceneNames.Launcher)
                {
                    partsBeforeMenu = PartLibrary.Loaded;
                }
            }

            SceneManager.sceneLoaded += Loaded;
            try
            {
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Studio);
                BaiyuandianIntro.EditorPreview = () => null;
                placesField.SetValue(null, emptyPlaces);
                GameSound.ReadBook = () => throw new InvalidOperationException("test sound book load failed");
                LogAssert.Expect(LogType.Exception, new Regex("test sound book load failed"));

                yield return new EnterPlayMode(expectDomainReload: false);
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.Launcher,
                    TimeSpan.FromSeconds(25), () => Assert.Fail("Launcher did not open after the sound load failed."));
                Assert.IsTrue(StudioOpening.Finished);
                Assert.IsNotNull(GameSound.Player);
                Assert.IsFalse(GameSound.Play(GameSound.Book.Tap).IsValid);
                Assert.IsFalse(partsBeforeMenu, "The menu must not wait for the parts.");
                yield return new WaitUntil(() => PartLibrary.TryFind("tank.standard", out _), TimeSpan.FromSeconds(25),
                    () => Assert.Fail("The parts never came behind the menu."));

                var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                SpaceJunkyardTests.Submit(menu.Q<Button>("settings"));
                Assert.IsTrue(menu.Q<Button>("back").enabledInHierarchy);
                SpaceJunkyardTests.Submit(menu.Q<Button>("back"));
                SpaceJunkyardTests.Submit(menu.Q<Button>("play"));
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard,
                    TimeSpan.FromSeconds(30), () => Assert.Fail("Play did not open Shipyard after the sound load failed."));
                yield return new ExitPlayMode();
            }
            finally
            {
                SceneManager.sceneLoaded -= Loaded;
                GameSound.ReadBook = readBook;
                BaiyuandianIntro.EditorPreview = preview;
                if (ReferenceEquals(placesField.GetValue(null), emptyPlaces))
                {
                    placesField.SetValue(null, previousPlaces);
                }
                EditorSceneManager.playModeStartScene = startScene;
                EditorSettings.enterPlayModeOptions = options;
                EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
            }
        }

        // The player may have left the menu before the clips are there.
        [UnityTest]
        public IEnumerator TheClipsComeWithoutAnyScreen()
        {
            yield return new EnterPlayMode();
            GameSound.BeginSilent();
            GameSound.StartAmbience();
            // What played before goes at the end of its frame.
            yield return null;
            yield return null;
            Assert.IsFalse(Heard(), "Nothing is loaded yet");
            GameSound.LoadLater();
            yield return new WaitUntil(Heard, TimeSpan.FromSeconds(25), () => Assert.Fail("The ambience did not start with its clip."));
            yield return new ExitPlayMode();

            static bool Heard()
            {
                return UnityEngine.Object.FindObjectsByType<AudioSource>()
                    .Any(source => source.isPlaying && source.clip != null && source.clip.name == GameSound.Ambience);
            }
        }

        [UnityTest]
        public IEnumerator StudioSceneHandsOffToTheLauncher()
        {
            Assert.AreEqual(Studio, SceneUtility.GetScenePathByBuildIndex(0));
            var previous = EditorSceneManager.playModeStartScene;
            try
            {
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Studio);
                yield return new EnterPlayMode();
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.Launcher,
                    TimeSpan.FromSeconds(25), () => Assert.Fail("Studio scene did not hand off to Launcher."));
                Assert.IsTrue(StudioOpening.Finished);
                var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                Assert.IsTrue(menu.Q<Button>("play").enabledInHierarchy);
                Assert.IsNotNull(GameSound.Player);
                yield return new ExitPlayMode();
            }
            finally
            {
                EditorSceneManager.playModeStartScene = previous;
            }
        }

        [UnityTest]
        public IEnumerator StudioHandsOffOnceEvenWhenLauncherActivationIsHeld()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            Assert.IsFalse(StudioOpening.Finished);
            var preview = BaiyuandianIntro.EditorPreview;
            AsyncOperation launcher = null;
            var launches = 0;
            try
            {
                BaiyuandianIntro.EditorPreview = () => null;
                GameOpening.AfterStudio(() =>
                {
                    launches++;
                    launcher = GameOpening.LoadLauncher();
                    launcher.allowSceneActivation = false;
                });
                Assert.AreEqual(0, launches);

                yield return SceneManager.LoadSceneAsync(0);
                yield return new WaitUntil(() => launcher != null && launcher.progress >= 0.9f,
                    TimeSpan.FromSeconds(25), () => Assert.Fail("Launcher never reached held activation."));
                yield return new WaitForSecondsRealtime(2);
                Assert.IsTrue(StudioOpening.Finished);
                Assert.AreEqual(1, launches);
                Assert.AreEqual(Studio, SceneManager.GetActiveScene().path);
                Assert.IsFalse(launcher.isDone);
                var lateHandoffs = 0;
                GameOpening.AfterStudio(() => lateHandoffs++);
                Assert.AreEqual(1, lateHandoffs);

                launcher.allowSceneActivation = true;
                yield return launcher;
                Assert.AreEqual(SceneNames.Launcher, SceneManager.GetActiveScene().name);
                Assert.AreEqual(1, launches);
            }
            finally
            {
                if (launcher != null) { launcher.allowSceneActivation = true; }
                BaiyuandianIntro.EditorPreview = preview;
            }
            yield return new ExitPlayMode();
        }
    }
}
