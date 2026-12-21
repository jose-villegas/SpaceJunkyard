using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;

namespace SpaceJunkyard.Tests
{
    // The game's saved settings are shared by every worktree and by the editor of the person at this machine, so the
    // tests keep what they choose in memory: each run starts as a new player, at the usual size, and changes nobody
    // else's settings.
    [SetUpFixture]
    public class PreferencesFixture
    {
        private IPreferences _game;
        private MemoryPreferences _own;

        [OneTimeSetUp]
        public void KeepInMemory()
        {
            _game = Preferences.Store;
            _own = new MemoryPreferences();
            Preferences.Store = _own;
        }

        [OneTimeTearDown]
        public void PutBack()
        {
            var last = Preferences.Store;
            Preferences.Store = _game;
            Assert.AreSame(_own, last, "A test left another store in place, which may have reached the shared settings");
        }

        private sealed class MemoryPreferences : IPreferences
        {
            private readonly Dictionary<string, object> _values = new();

            public bool Has(string key)
            {
                return _values.ContainsKey(key);
            }

            public int GetInt(string key, int fallback)
            {
                return _values.TryGetValue(key, out var value) && value is int saved ? saved : fallback;
            }

            public float GetFloat(string key, float fallback)
            {
                return _values.TryGetValue(key, out var value) && value is float saved ? saved : fallback;
            }

            public string GetString(string key, string fallback)
            {
                return _values.TryGetValue(key, out var value) && value is string saved ? saved : fallback;
            }

            public void SetInt(string key, int value)
            {
                _values[key] = value;
            }

            public void SetFloat(string key, float value)
            {
                _values[key] = value;
            }

            public void SetString(string key, string value)
            {
                _values[key] = value;
            }

            public void Delete(string key)
            {
                _values.Remove(key);
            }

            public void Save()
            {
            }
        }
    }
}
