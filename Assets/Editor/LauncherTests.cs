using System.Collections;
using NUnit.Framework;
using Shared.Baiyuandian;
using Shared.Localization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public class LauncherTests
    {
        private const string Preference = "SpaceJunkyard.Language";

        [UnityTest]
        public IEnumerator Launcher_RestoresChoiceAndCarriesChangesIntoGameplay()
        {
            yield return new EnterPlayMode();
            var previous = PlayerPrefs.HasKey(Preference) ? PlayerPrefs.GetString(Preference) : null;
            try
            {
                PlayerPrefs.SetString(Preference, "ja");
                Assert.AreEqual("Assets/Scenes/Launcher.unity", SceneUtility.GetScenePathByBuildIndex(0));
                yield return SceneManager.LoadSceneAsync(0);
                yield return null;
                var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                yield return CheckIntro(menu);
                Assert.AreEqual("プレイ", menu.Q<Button>("play").text);
                Submit(menu, "settings");
                yield return null;
                var choices = menu.Q<ScrollView>("choices");
                Assert.AreEqual(20, choices.contentContainer.childCount);
                Assert.IsTrue(choices.Q<Button>("ja").ClassListContains("selected"));
                Submit(menu, "auto");
                Assert.IsEmpty(PlayerPrefs.GetString(Preference));
                Assert.IsTrue(choices.Q<Button>("auto").ClassListContains("selected"));
                Submit(menu, "es-419");
                Assert.AreEqual("es-419", PlayerPrefs.GetString(Preference));
                Assert.AreEqual("Idioma", menu.Q<Label>("language").text);
                Submit(menu, "back");
                Assert.AreEqual("Jugar", menu.Q<Button>("play").text);
                Submit(menu, "play");
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Shipyard",
                    System.TimeSpan.FromSeconds(30), () => Assert.Fail("Play did not open the shipyard"));
                yield return null;
                var yard = GameObject.Find("Shipyard").GetComponent<UIDocument>().rootVisualElement;
                Assert.AreEqual("Lanzar", yard.Q<Button>("launch").text);
                Submit(yard, "launch");
                yield return null;
                Assert.AreEqual("Shipyard", SceneManager.GetActiveScene().name);
                StringAssert.Contains("Falta: Propulsor", yard.Q<Label>("status").text);
                Submit(yard, "example");
                Submit(yard, "launch");
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "SampleScene",
                    System.TimeSpan.FromSeconds(60), () => Assert.Fail("Launch did not enter gameplay"));
                yield return null;
                var commands = GameObject.Find("Commands").GetComponent<UIDocument>().rootVisualElement;
                Assert.AreEqual("Recolectar", commands.Q<Button>("collect").text);
                Assert.AreEqual("es-419", LocalizerHost.Current.Language.Code);
                yield return SceneManager.LoadSceneAsync(0);
                yield return null;
                Assert.IsNull(GameObject.Find("Baiyuandian"));
                var home = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
                Assert.IsTrue(home.Q<Button>("play").enabledInHierarchy);
                Assert.AreEqual("Jugar", home.Q<Button>("play").text);
            }
            finally
            {
                if (previous == null)
                {
                    PlayerPrefs.DeleteKey(Preference);
                }
                else
                {
                    PlayerPrefs.SetString(Preference, previous);
                }
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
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
