using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Menu;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Menu
{
    // The settings over a screen that is not the launcher. How they look and answer there is in LanguagePopUpTests,
    // VolumeStepsTests and PhoneSizeTests.
    public class SettingsScreenTests
    {
        private const string EffectsPreference = "SpaceJunkyard.Volume.Effects";

        private BarePanel _panel;
        private Button _behind;
        private SettingsScreen _settings;
        private int _closed;

        [UnityTearDown]
        public IEnumerator Leave()
        {
            _settings?.Dispose();
            _settings = null;
            _panel?.Dispose();
            _panel = null;
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
        }

        [UnityTest]
        public IEnumerator ClosedTheyLeaveTheScreenBehindAlone()
        {
            yield return Show();
            Assert.AreSame(_behind, Under(_behind), "Closed");

            _settings.Open();
            yield return Settle();
            Assert.Greater(_settings.Sheet.worldBound.height, 200, "Open");
            Assert.AreNotSame(_behind, Under(_settings.Sheet), "The sheet takes its own taps");

            Press("back");
            yield return Settle();
            Assert.AreEqual(1, _closed, "The screen behind hears of it once");
            Assert.AreEqual(DisplayStyle.None, _settings.Sheet.resolvedStyle.display);
            Assert.AreSame(_behind, Under(_behind), "Closed again");
        }

        [UnityTest]
        public IEnumerator TheWayBackSavesTheVolumes()
        {
            yield return Show();
            var putBack = _settings.RememberVolumes();
            try
            {
                GameSound.Player.SetVolume(GameSound.Effects, 1);
                _settings.Open();
                Press("effects-less");
                Assert.AreEqual(0.8f, GameSound.Player.GetVolume(GameSound.Effects), 0.001f, "Heard at once");
                Press("back");
                Assert.AreEqual(0.8f, Preferences.Store.GetFloat(EffectsPreference, -1), 0.001f);
            }
            finally
            {
                putBack();
            }
        }

        // A screen that is enabled again runs the same layout a second time.
        [UnityTest]
        public IEnumerator TheSameLayoutStartsAnewWithTheLanguagesClosed()
        {
            yield return Show();
            _settings.Open();
            Press("language-choice");
            yield return Settle();
            Assert.AreEqual(DisplayStyle.Flex, _settings.Popup.resolvedStyle.display);

            _settings.Dispose();
            _settings = new SettingsScreen(_panel.Root);
            yield return Settle();
            Assert.AreEqual(DisplayStyle.None, _settings.Popup.resolvedStyle.display, "The languages");
            Assert.AreEqual(DisplayStyle.None, _settings.Sheet.resolvedStyle.display, "The settings");
            Assert.IsTrue(_settings.Sheet.enabledSelf, "They answer again");
            Assert.AreEqual(UiSize.Choices.Length, _settings.Sheet.Q("sizes").Query<Button>().ToList().Count, "Each size once");
            Assert.AreEqual(20, _settings.Popup.Q<ScrollView>("choices").contentContainer.Query<Button>().ToList().Count, "Each language once");
        }

        private IEnumerator Show()
        {
            yield return new EnterPlayMode();
            _panel = new BarePanel();
            _behind = new Button();
            _behind.StretchToParentSize();
            _panel.Root.Add(_behind);
            var host = new VisualElement { name = "settings-screen" };
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Settings.uxml").CloneTree(host);
            _panel.Root.Add(host);
            _closed = 0;
            _settings = new SettingsScreen(_panel.Root);
            _settings.Closed += () => _closed++;
            yield return Settle();
        }

        private static IEnumerator Settle()
        {
            yield return null;
            yield return null;
        }

        private VisualElement Under(VisualElement element)
        {
            return _panel.Root.panel.Pick(element.worldBound.center);
        }

        private void Press(string name)
        {
            SpaceJunkyardTests.Submit(_panel.Root.Q<Button>(name));
        }
    }
}
