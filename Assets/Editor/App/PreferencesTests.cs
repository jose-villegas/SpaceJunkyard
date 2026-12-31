using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceJunkyard.Tests.App
{
    public class PreferencesTests
    {
        // Keys of one test alone, so that it changes nothing a player or another run has saved.
        private const string Prefix = "SpaceJunkyard.Tests.Preferences.";
        // The project's Play Mode options, kept through the domain reload of the test that turns reloading on.
        private const string PlayModeOptions = "SpaceJunkyard.Tests.PlayModeOptions";
        // Every worktree and the editor of the person at this machine share one PlayerPrefs store, so only the game's
        // store, the run that refuses it and this file's own check of it may name it.
        private static readonly string[] Allowed =
        {
            "Assets/Source/Presentation/App/Preferences.cs", "Assets/Editor/TestRunPreferences.cs",
            "Assets/Editor/App/PreferencesTests.cs"
        };

        // Forgotten by a domain reload.
        private static bool _sameDomain;

        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
            if (SessionState.GetBool(PlayModeOptions + ".Kept", false))
            {
                EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool(PlayModeOptions + ".Enabled", true);
                EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)SessionState.GetInt(PlayModeOptions, 0);
                SessionState.EraseBool(PlayModeOptions + ".Kept");
            }
        }

        [Test]
        public void OnlyTheGamesStoreReachesPlayerPrefs()
        {
            var reaching = new[] { "Assets/Source", "Assets/Editor" }
                .SelectMany(folder => Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories))
                .Select(path => path.Replace('\\', '/'))
                .Where(path => !Allowed.Contains(path) && Regex.IsMatch(File.ReadAllText(path), @"\bPlayerPref"))
                .ToList();
            CollectionAssert.IsEmpty(reaching);
        }

        [Test]
        public void RealStoreRefusesWorkWhileTestsRun()
        {
            var key = Prefix + Guid.NewGuid().ToString("N");
            var real = new PlayerPreferences();
            Assert.Throws<InvalidOperationException>(() => real.Has(key));
            Assert.Throws<InvalidOperationException>(() => real.SetInt(key, 1));
            Assert.Throws<InvalidOperationException>(real.Save);
            Assert.IsFalse(PlayerPrefs.HasKey(key));
        }

        // However it ends: Cancel calls nobody, and may leave the test's Play Mode on.
        [Test]
        public void EndOfAnyRunRestoresStoresAndUi()
        {
            Assert.IsTrue(TestRunPreferences.IsRunActive, "The framework still says whether tests run");
            TestRunPreferences.Watch(true, false);
            Assert.AreSame(TestRunPreferences.Own, Preferences.Store);
            TestRunPreferences.Watch(false, true);
            Assert.AreSame(TestRunPreferences.Own, Preferences.Store, "The game may still save as Play Mode ends");
            Assert.IsTrue(PlayerPreferences.Refused);
            try
            {
                var ui = (UiMotion.Reduced, UiSize.Percent, UiSize.Dpi, UiSize.Scale);
                UiMotion.Reduced = !ui.Reduced;
                UiSize.Dpi = 326;
                UiSize.Scale = 2;
                UiSize.Choose(ui.Percent == 130 ? 115 : 130);
                TestRunPreferences.Watch(false, false);
                Assert.AreEqual(ui, (UiMotion.Reduced, UiSize.Percent, UiSize.Dpi, UiSize.Scale));
                Assert.IsInstanceOf<PlayerPreferences>(Preferences.Store);
                Assert.IsFalse(PlayerPreferences.Refused);
            }
            finally
            {
                new TestRunPreferences().RunStarted(null);
            }
            Assert.AreSame(TestRunPreferences.Own, Preferences.Store);
            Assert.IsTrue(PlayerPreferences.Refused);
        }

        // As a test that enters Play Mode with reloading on, or a script change during a run, would.
        [UnityTest]
        public IEnumerator DomainReloadDuringARunKeepsTheRunsStore()
        {
            SessionState.SetBool(PlayModeOptions + ".Enabled", EditorSettings.enterPlayModeOptionsEnabled);
            SessionState.SetInt(PlayModeOptions, (int)EditorSettings.enterPlayModeOptions);
            SessionState.SetBool(PlayModeOptions + ".Kept", true);
            EditorSettings.enterPlayModeOptionsEnabled = false;
            _sameDomain = true;
            yield return new EnterPlayMode();
            Assert.IsFalse(_sameDomain, "Play Mode reloaded the scripts");
            Assert.AreSame(TestRunPreferences.Own, Preferences.Store, "The game started on the run's store");
            Assert.IsTrue(PlayerPreferences.Refused);
            Assert.AreEqual(100, UiSize.Percent);
        }

        [Test]
        public void GamesStoreKeepsEachKindInPlayerPrefsUntilDeleted()
        {
            var store = new PlayerPreferences();
            var run = Prefix + Guid.NewGuid().ToString("N") + ".";
            var keys = new[] { run + "Size", run + "Volume", run + "Language" };
            PlayerPreferences.Refused = false;
            try
            {
                store.SetInt(keys[0], 130);
                store.SetFloat(keys[1], 0.3f);
                store.SetString(keys[2], "es-419");
                store.Save();
                Assert.AreEqual(130, PlayerPrefs.GetInt(keys[0]));
                Assert.AreEqual(0.3f, PlayerPrefs.GetFloat(keys[1]));
                Assert.AreEqual("es-419", PlayerPrefs.GetString(keys[2]));
                Assert.IsTrue(keys.All(store.Has));
                Assert.AreEqual((130, 0.3f, "es-419"),
                    (store.GetInt(keys[0], 100), store.GetFloat(keys[1], 1), store.GetString(keys[2], "")));
                foreach (var key in keys)
                {
                    store.Delete(key);
                }
                store.Save();
                Assert.IsFalse(keys.Any(PlayerPrefs.HasKey));
                Assert.AreEqual((100, 1f, ""),
                    (store.GetInt(keys[0], 100), store.GetFloat(keys[1], 1), store.GetString(keys[2], "")));
            }
            finally
            {
                // The guard first, so that a failed clean-up cannot leave it off.
                PlayerPreferences.Refused = true;
                foreach (var key in keys)
                {
                    PlayerPrefs.DeleteKey(key);
                }
                PlayerPrefs.Save();
            }
        }
    }
}
