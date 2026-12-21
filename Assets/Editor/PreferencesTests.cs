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
        // Keys of this test alone, so that it changes nothing that a player or another run has saved.
        private const string Prefix = "SpaceJunkyard.Tests.Preferences.";
        // Every worktree and the editor of the person at this machine share one PlayerPrefs store, so only the store
        // the game installs, and this file's own check of it, may reach it.
        private static readonly string[] Allowed =
        {
            "Assets/Source/Presentation/Preferences.cs", "Assets/Editor/PreferencesTests.cs"
        };

        [Test]
        public void OnlyTheGamesStoreReachesPlayerPrefs()
        {
            var reaching = new[] { "Assets/Source", "Assets/Editor" }
                .SelectMany(folder => Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories))
                .Select(path => path.Replace('\\', '/'))
                .Where(path => !Allowed.Contains(path) && Regex.IsMatch(File.ReadAllText(path), @"\bPlayerPrefs"))
                .ToList();
            CollectionAssert.IsEmpty(reaching);
            Assert.IsNotInstanceOf<PlayerPreferences>(Preferences.Store, "The tests keep what they choose in memory");
        }

        [Test]
        public void GamesStoreKeepsEachKindInPlayerPrefsUntilDeleted()
        {
            var store = new PlayerPreferences();
            var keys = new[] { Prefix + "Size", Prefix + "Volume", Prefix + "Language" };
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
            }
        }
    }
}
