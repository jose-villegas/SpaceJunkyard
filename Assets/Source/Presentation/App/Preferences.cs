using System;
using System.Collections.Generic;
using Shared.Localization;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // What the player chose, kept between games.
    internal interface IPreferences
    {
        bool Has(string key);

        int GetInt(string key, int fallback);

        float GetFloat(string key, float fallback);

        string GetString(string key, string fallback);

        void SetInt(string key, int value);

        void SetFloat(string key, float value);

        void SetString(string key, string value);

        void Delete(string key);

        void Save();
    }

    // Test runs put a store of their own in place, as PlayerPrefs is shared by every editor of this project on the
    // machine.
    internal static class Preferences
    {
        internal static IPreferences Store { get; set; } = new PlayerPreferences();
    }

    internal sealed class SessionPreferences : IPreferences
    {
        private readonly Dictionary<string, object> _values = new();

        public bool Has(string key) => _values.ContainsKey(key);
        public int GetInt(string key, int fallback) => Get(key, fallback);
        public float GetFloat(string key, float fallback) => Get(key, fallback);
        public string GetString(string key, string fallback) => Get(key, fallback);
        public void SetInt(string key, int value) => _values[key] = value;
        public void SetFloat(string key, float value) => _values[key] = value;
        public void SetString(string key, string value) => _values[key] = value;
        public void Delete(string key) => _values.Remove(key);
        public void Save()
        {
        }

        private T Get<T>(string key, T fallback) => _values.TryGetValue(key, out var value) && value is T typed ? typed : fallback;
    }

    internal sealed class PlayerPreferences : IPreferences
    {
        // Set while tests run, so that a test that reaches the real store fails instead of changing someone's settings.
        internal static bool Refused { get; set; }

        public bool Has(string key)
        {
            Check();
            return PlayerPrefs.HasKey(key);
        }

        public int GetInt(string key, int fallback)
        {
            Check();
            return PlayerPrefs.GetInt(key, fallback);
        }

        public float GetFloat(string key, float fallback)
        {
            Check();
            return PlayerPrefs.GetFloat(key, fallback);
        }

        public string GetString(string key, string fallback)
        {
            Check();
            return PlayerPrefs.GetString(key, fallback);
        }

        public void SetInt(string key, int value)
        {
            Check();
            PlayerPrefs.SetInt(key, value);
        }

        public void SetFloat(string key, float value)
        {
            Check();
            PlayerPrefs.SetFloat(key, value);
        }

        public void SetString(string key, string value)
        {
            Check();
            PlayerPrefs.SetString(key, value);
        }

        public void Delete(string key)
        {
            Check();
            PlayerPrefs.DeleteKey(key);
        }

        public void Save()
        {
            Check();
            PlayerPrefs.Save();
        }

        private static void Check()
        {
            if (Refused)
            {
                throw new InvalidOperationException("Tests keep saved settings in memory; this would change the real ones");
            }
        }
    }

    // The language choice, kept in whichever store is in place when it is read or written.
    internal sealed class PreferredLanguage : ILanguageStore
    {
        private readonly string _key;

        internal PreferredLanguage(string key)
        {
            _key = key;
        }

        public string Read()
        {
            return Preferences.Store.GetString(_key, string.Empty);
        }

        public void Write(string code)
        {
            Preferences.Store.SetString(_key, code ?? string.Empty);
        }

        public void Flush()
        {
            Preferences.Store.Save();
        }
    }
}
