using NUnit.Framework;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The tests lay the game out at its usual size, whatever UI size was saved by someone playing in an editor on this
    // machine, and leave that choice as they found it.
    [SetUpFixture]
    public class UiSizeFixture
    {
        private const string Preference = "SpaceJunkyard.UiSize";
        private int? _saved;

        [OneTimeSetUp]
        public void SetAside()
        {
            _saved = PlayerPrefs.HasKey(Preference) ? PlayerPrefs.GetInt(Preference) : null;
            PlayerPrefs.DeleteKey(Preference);
            PlayerPrefs.Save();
        }

        [OneTimeTearDown]
        public void PutBack()
        {
            if (_saved is { } saved)
            {
                PlayerPrefs.SetInt(Preference, saved);
            }
            else
            {
                PlayerPrefs.DeleteKey(Preference);
            }
            PlayerPrefs.Save();
        }
    }
}
