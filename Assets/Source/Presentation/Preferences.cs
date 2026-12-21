using Shared.Localization;
using UnityEngine;

namespace SpaceJunkyard.Presentation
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

    // Tests put a store of their own in place, as PlayerPrefs is shared by every editor of this project on the machine.
    internal static class Preferences
    {
        internal static IPreferences Store { get; set; } = new PlayerPreferences();
    }

    internal sealed class PlayerPreferences : IPreferences
    {
        public bool Has(string key)
        {
            return PlayerPrefs.HasKey(key);
        }

        public int GetInt(string key, int fallback)
        {
            return PlayerPrefs.GetInt(key, fallback);
        }

        public float GetFloat(string key, float fallback)
        {
            return PlayerPrefs.GetFloat(key, fallback);
        }

        public string GetString(string key, string fallback)
        {
            return PlayerPrefs.GetString(key, fallback);
        }

        public void SetInt(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
        }

        public void SetFloat(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
        }

        public void SetString(string key, string value)
        {
            PlayerPrefs.SetString(key, value);
        }

        public void Delete(string key)
        {
            PlayerPrefs.DeleteKey(key);
        }

        public void Save()
        {
            PlayerPrefs.Save();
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
