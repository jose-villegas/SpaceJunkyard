using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Tests;
using UnityEngine;
using UnityEngine.TestTools;

// Outside the game's test namespace, as the packages' tests are: their Play Mode starts the game's UI size and sound too.
namespace SpaceJunkyard.Outside
{
    public class OutsidePreferencesTests
    {
        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
        }

        [UnityTest]
        public IEnumerator PlayModeOfAnyTestReadsTheRunsOwnStore()
        {
            Assert.AreSame(TestRunPreferences.Own, Preferences.Store, "Not the person at this machine's settings");
            Preferences.Store.SetInt("SpaceJunkyard.UiSize", 130);
            Preferences.Store.SetFloat("SpaceJunkyard.Volume.Effects", 0.3f);
            yield return new EnterPlayMode();
            Assert.AreEqual(130, UiSize.Percent);
            Assert.AreEqual(0.3f, GameSound.Player.GetVolume(GameSound.Effects), 0.001f);
        }
    }
}
