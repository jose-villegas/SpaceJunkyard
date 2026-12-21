using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class PreferencesTests
    {
        // Keys of this run alone, so that it changes nothing a player or another run has saved, even its own test.
        private static readonly string Prefix = $"SpaceJunkyard.Tests.Preferences.{Guid.NewGuid():N}.";
        // Every worktree and the editor of the person at this machine share one PlayerPrefs store, so only the game's
        // store, the run that refuses it and this file's own check of it may name it.
        private static readonly string[] Allowed =
        {
            "Assets/Source/Presentation/Preferences.cs", "Assets/Editor/TestRunPreferences.cs",
            "Assets/Editor/PreferencesTests.cs"
        };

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
            var real = new PlayerPreferences();
            Assert.Throws<InvalidOperationException>(() => real.Has(Prefix + "Refused"));
            Assert.Throws<InvalidOperationException>(() => real.SetInt(Prefix + "Refused", 1));
            Assert.Throws<InvalidOperationException>(real.Save);
            Assert.IsFalse(PlayerPrefs.HasKey(Prefix + "Refused"));
        }

        [Test]
        public void GamesStoreKeepsEachKindInPlayerPrefsUntilDeleted()
        {
            var store = new PlayerPreferences();
            var keys = new[] { Prefix + "Size", Prefix + "Volume", Prefix + "Language" };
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
                foreach (var key in keys)
                {
                    PlayerPrefs.DeleteKey(key);
                }
                PlayerPrefs.Save();
                PlayerPreferences.Refused = true;
            }
        }
    }
}
