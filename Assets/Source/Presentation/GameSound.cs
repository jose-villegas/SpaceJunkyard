using System;
using Shared.Sound;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // The one player and the one pair of ears, kept from the first scene to the last.
    internal static class GameSound
    {
        internal const string Effects = "Effects";
        internal const string Ambience = "Ambience";
        private const string Preference = "SpaceJunkyard.Volume.";
        private const int Voices = 12;

        private static SoundHandle _action;
        private static int _acted;

        // Raised for every sound that really starts.
        internal static event Action<Sound> Played;

        internal static SoundBook Book { get; private set; }
        internal static SoundPlayer Player { get; private set; }

        internal static SoundHandle Play(Sound sound, float volume = 1, float pitch = 1)
        {
            if (Player == null)
            {
                return SoundHandle.None;
            }
            var handle = Player.Play(sound, volume, pitch);
            if (handle.IsValid)
            {
                Played?.Invoke(sound);
            }
            return handle;
        }

        // What the player's hand just did. One press makes one sound, and the last thing it did says the most.
        internal static void Act(Sound sound)
        {
            if (_acted == Time.frameCount)
            {
                Player?.Stop(_action, 0);
            }
            _acted = Time.frameCount;
            _action = Play(sound);
        }

        // The answer to this press is a moment away, and its sound is the one to hear.
        internal static void Await()
        {
            if (_acted != Time.frameCount)
            {
                _acted = Time.frameCount;
                _action = SoundHandle.None;
            }
        }

        // Buttons report after their own work is done, so an action has already spoken for the press.
        internal static void Tap()
        {
            if (_acted != Time.frameCount)
            {
                Play(Book.Tap);
            }
        }

        // Every scene asks for it. It starts once and carries on.
        internal static void StartAmbience()
        {
            Player?.Play(Book.Ambience);
        }

        internal static void Use(SoundBook book)
        {
            Player?.Dispose();
            Player = new SoundPlayer(Voices, new Volumes(), Effects, Ambience);
            // Without the asset the game is silent, not broken.
            Book = book != null ? book : ScriptableObject.CreateInstance<SoundBook>();
            _action = SoundHandle.None;
            _acted = -1;
        }

        // Loads the clips before the first scene, so that no sound has to wait for one.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            Player = null;
            Played = null;
            Use(Resources.Load<SoundBook>("GameSounds"));
            // Cameras come and go with their scenes, and two are loaded while the yard opens over a flight.
            UnityEngine.Object.DontDestroyOnLoad(new GameObject("Ears", typeof(AudioListener)));
        }

        private sealed class Volumes : IVolumeStore
        {
            public float Load(string group, float fallback)
            {
                return PlayerPrefs.GetFloat(Preference + group, fallback);
            }

            public void Save(string group, float volume)
            {
                PlayerPrefs.SetFloat(Preference + group, volume);
                PlayerPrefs.Save();
            }
        }
    }
}
