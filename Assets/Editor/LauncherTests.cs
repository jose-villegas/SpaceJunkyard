using System.Collections;
using NUnit.Framework;
using Shared.Baiyuandian;
using Shared.Localization;
using Shared.Persistence;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Saves;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public class LauncherTests
    {
        private const string Preference = "SpaceJunkyard.Language";

        private string _folder;

        [UnityTearDown]
        public IEnumerator LeaveLauncher()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
            ShipyardTests.RemoveDraftFolder(ref _folder);
        }

        [UnityTest]
        public IEnumerator Launcher_RestoresChoiceAndCarriesChangesIntoGameplay()
        {
            yield return new EnterPlayMode();
            var previous = Preferences.Store.Has(Preference) ? Preferences.Store.GetString(Preference, "") : null;
            var disk = new MemoryBackend();
            GameStore.Use(disk);
            try
            {
                Preferences.Store.SetString(Preference, "ja");
                Assert.AreEqual("Assets/Scenes/Launcher.unity", SceneUtility.GetScenePathByBuildIndex(0));
                yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return null;
                var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                yield return CheckIntro(menu);
                Assert.AreEqual("プレイ", menu.Q<Button>("play").text);
                Submit(menu, "settings");
                yield return null;
                Assert.AreEqual("日本語", menu.Q<Button>("language-choice").text, "The choice, in its own name");
                Submit(menu, "language-choice");
                yield return null;
                var choices = menu.Q<ScrollView>("choices");
                Assert.AreEqual(20, choices.contentContainer.Query<Button>().ToList().Count);
                Assert.IsTrue(choices.Q<Button>("ja").ClassListContains("selected"));
                Submit(menu, "auto");
                Assert.IsEmpty(Preferences.Store.GetString(Preference, ""));
                Assert.IsTrue(choices.Q<Button>("auto").ClassListContains("selected"));
                Assert.AreEqual(choices.Q<Button>("auto").text, menu.Q<Button>("language-choice").text);
                Submit(menu, "language-choice");
                Submit(menu, "es-419");
                Assert.AreEqual("es-419", Preferences.Store.GetString(Preference, ""));
                Assert.AreEqual(choices.Q<Button>("es-419").text, menu.Q<Button>("language-choice").text);
                Assert.AreEqual("Idioma", menu.Q<Label>("language").text);
                Submit(menu, "back");
                Assert.AreEqual("Jugar", menu.Q<Button>("play").text);
                Submit(menu, "play");
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard,
                    System.TimeSpan.FromSeconds(30), () => Assert.Fail("Play did not open the shipyard"));
                yield return null;
                var yard = UseYard();
                Assert.AreEqual("Lanzar", yard.Q<Button>("launch").text);
                Submit(yard, "launch");
                yield return null;
                Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name);
                StringAssert.Contains("Falta: Propulsor", ShipyardTests.Words(yard));
                Submit(yard, "open");
                Submit(yard, "design-mochi");
                Submit(yard, "launch");
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.SampleScene,
                    System.TimeSpan.FromSeconds(60), () => Assert.Fail("Launch did not enter gameplay"));
                yield return null;
                var commands = GameObject.Find("Commands").GetComponent<UIDocument>().rootVisualElement;
                Assert.AreEqual("Recolectar", SpaceJunkyardTests.Word(commands, "collect"));
                Assert.AreEqual("es-419", LocalizerHost.Current.Language.Code);
                yield return SpaceJunkyardTests.AwaitChange(() => disk.ReadAsync(AutoSlot.Name, false).Result.Status == SaveStatus.Done);
                yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return null;
                Assert.IsNull(GameObject.Find("Baiyuandian"));
                var home = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                Assert.IsTrue(home.Q<Button>("play").enabledInHierarchy);
                yield return SpaceJunkyardTests.AwaitChange(() => home.Q("home").ClassListContains("offered"));
                Assert.AreEqual("Nueva partida", home.Q<Button>("play").text, "The game has saved itself");
            }
            finally
            {
                if (previous == null)
                {
                    Preferences.Store.Delete(Preference);
                }
                else
                {
                    Preferences.Store.SetString(Preference, previous);
                }
                Preferences.Store.Save();
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator Launcher_UiSizeIsSavedAndScalesEveryPanel()
        {
            const string size = "SpaceJunkyard.UiSize";
            var previous = Preferences.Store.Has(size) ? Preferences.Store.GetInt(size, 0) : (int?)null;
            Preferences.Store.Delete(size);
            yield return new EnterPlayMode();
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return null;
                var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                yield return CheckIntro(menu);
                var usual = menu.panel.visualTree.layout.width;
                Submit(menu, "settings");
                yield return null;
                Assert.AreEqual("UI size", menu.Q<Label>("size-label").text);
                CollectionAssert.AreEqual(new[] { "100%", "115%", "130%" },
                    menu.Q("sizes").Query<Button>().ToList().ConvertAll(button => button.text));
                Assert.IsTrue(menu.Q("size-100").ClassListContains("selected"));
                Submit(menu, "size-130");
                Assert.AreEqual(130, Preferences.Store.GetInt(size, 0));
                Assert.IsTrue(menu.Q("size-130").ClassListContains("selected"));
                Assert.IsFalse(menu.Q("size-100").ClassListContains("selected"));
                yield return null;
                yield return null;
                Assert.AreEqual(usual / 1.3f, menu.panel.visualTree.layout.width, 1, "Everything is drawn larger");
                Submit(menu, "back");
                Submit(menu, "play");
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == SceneNames.Shipyard,
                    System.TimeSpan.FromSeconds(30), () => Assert.Fail("Play did not open the shipyard"));
                yield return null;
                yield return null;
                var yard = UseYard();
                Assert.AreEqual(usual / 1.3f, yard.panel.visualTree.layout.width, 1, "The yard too");
                yield return new ExitPlayMode();
                yield return new EnterPlayMode();
                Assert.AreEqual(130, Presentation.UiSize.Percent, "Kept for the next game");
            }
            finally
            {
                if (previous == null)
                {
                    Preferences.Store.Delete(size);
                }
                else
                {
                    Preferences.Store.SetInt(size, previous.Value);
                }
                Preferences.Store.Save();
            }
            yield return new ExitPlayMode();
        }

        // The editor may enter Play Mode in the open scene without loading it, as a phone loads its first scene.
        [UnityTest]
        public IEnumerator Launcher_UiSizeReachesTheSceneOpenBeforePlay()
        {
            const string size = "SpaceJunkyard.UiSize";
            var previous = Preferences.Store.Has(size) ? Preferences.Store.GetInt(size, 0) : (int?)null;
            TestRunPreferences.SkipIntro();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Launcher.unity");
            var settings = Object.FindAnyObjectByType<UIDocument>().panelSettings;
            var own = settings.scale;
            Preferences.Store.SetInt(size, 130);
            yield return new EnterPlayMode();
            try
            {
                yield return null;
                yield return null;
                Assert.AreEqual(130, Presentation.UiSize.Percent);
                Assert.AreEqual(own * 1.3f, settings.scale, 0.01f, "The launcher is drawn larger too");
            }
            finally
            {
                if (previous == null)
                {
                    Preferences.Store.Delete(size);
                }
                else
                {
                    Preferences.Store.SetInt(size, previous.Value);
                }
                Preferences.Store.Save();
            }
            yield return new ExitPlayMode();
            Assert.AreEqual(own, settings.scale, "The asset gets its own size back");
        }

        private VisualElement UseYard()
        {
            var host = GameObject.Find("Shipyard");
            ShipyardTests.UseDraftFolder(host.GetComponent<Shipyard>(), ref _folder);
            return host.GetComponent<UIDocument>().rootVisualElement;
        }

        private static IEnumerator CheckIntro(VisualElement menu)
        {
            var play = menu.Q<Button>("play");
            if (!string.IsNullOrEmpty(BaiyuandianIntro.EditorPreview?.Invoke()))
            {
                Assert.IsTrue(BaiyuandianIntro.Played);
                Assert.IsFalse(play.enabledInHierarchy);
                var intro = GameObject.Find("Baiyuandian").GetComponent<BaiyuandianIntro>();
                Assert.IsNotNull(intro.Sound);
                yield return new WaitUntil(() => intro == null, System.TimeSpan.FromSeconds(25),
                    () => Assert.Fail("Studio video blocked the launcher"));
            }
            Assert.IsTrue(play.enabledInHierarchy);
        }

        private static void Submit(VisualElement menu, string name)
        {
            var button = menu.Q<Button>(name);
            Assert.IsTrue(button.enabledInHierarchy, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}
