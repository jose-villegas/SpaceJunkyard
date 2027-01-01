using System;
using Shared.Sound;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceJunkyard.Presentation.App
{
    // The one player and the one pair of ears, kept from the first scene to the last.
    internal static class GameSound
    {
        internal const string Effects = "Effects";
        internal const string Ambience = "Ambience";
        private const string Preference = "SpaceJunkyard.Volume.";
        private const string BookResource = "GameSounds";
        private const int Voices = 12;

        private static AudioListener _ears;
        private static bool _pressing;
        private static bool _answered;
        private static bool _unsaved;
        private static bool _loaded;
        private static bool _ambient;

        // Raised for every sound that really starts.
        internal static event Action<Sound> Played;
        // The player asked for something that did not happen.
        internal static event Action Refused;

        internal static SoundBook Book { get; private set; }
        internal static SoundPlayer Player { get; private set; }

#if UNITY_EDITOR
        internal static Func<SoundBook> ReadBook { get; set; } = LoadBook;
#endif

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

        // Does a button's own work. What that says is the button's answer and takes the place of its tap.
        internal static void Press(Action work)
        {
            _answered = false;
            _pressing = true;
            var done = false;
            try
            {
                work();
                done = true;
            }
            finally
            {
                _pressing = false;
                // No tap follows work that failed, so the next one must not find its answer.
                _answered &= done;
            }
        }

        // What the player's hand just did, with a button or on the ship itself.
        internal static void Act(Sound sound)
        {
            Await();
            // Felt too, even with the sound off.
            if (Book != null && sound == Book.Refuse)
            {
                Refused?.Invoke();
            }
            Play(sound);
        }

        // The button being pressed is answered, or will be by whoever finds out.
        internal static void Await()
        {
            _answered |= _pressing;
        }

        // Follows the work of every button.
        internal static void Tap()
        {
            if (!_answered)
            {
                Play(Book.Tap);
            }
            _answered = false;
        }

        // Every scene asks for it. It starts once and carries on. Before its clip is there, it starts with that.
        internal static void StartAmbience()
        {
            _ambient = true;
            Player?.Play(Book.Ambience);
        }

        internal static void Use(SoundBook book)
        {
            Player?.Dispose();
            Player = new SoundPlayer(Voices, new Volumes(), Effects, Ambience);
            // Without the asset the game is silent, not broken.
            Book = book != null ? book : ScriptableObject.CreateInstance<SoundBook>();
            _answered = _pressing = _unsaved = false;
        }

        // A volume changes at once but is written down only now, as that may take a moment.
        internal static void SaveVolumes()
        {
            if (!_unsaved)
            {
                return;
            }
            _unsaved = false;
            Preferences.Store.SetFloat(Preference + Effects, Player.GetVolume(Effects));
            Preferences.Store.SetFloat(Preference + Ambience, Player.GetVolume(Ambience));
            Preferences.Store.Save();
        }

        // Loads the game's clips before its first scene needs them.
        internal static void Begin()
        {
            BeginSilent();
#if UNITY_EDITOR
            Take(ReadBook());
#else
            Take(LoadBook());
#endif
        }

        // Behind a screen that is shown already. It belongs to no screen, so the clips also come if the player goes on before.
        internal static void LoadLater()
        {
            if (_loaded)
            {
                return;
            }
            _loaded = true;
#if UNITY_EDITOR
            if (ReadBook != LoadBook)
            {
                Take(ReadBook());
                return;
            }
#endif
            var asked = Resources.LoadAsync<SoundBook>(BookResource);
            asked.completed += _ => Take((SoundBook)asked.asset);
        }

        private static void Take(SoundBook book)
        {
            _loaded = true;
            if (book == null)
            {
                return;
            }
            Book = book;
            if (_ambient)
            {
                StartAmbience();
            }
        }

        // Volumes and ears, but no clips yet.
        internal static void BeginSilent()
        {
            Played = null;
            _loaded = _ambient = false;
            try
            {
                Use(null);
            }
            catch
            {
                // Volume controls still need a working player if loading preferences failed.
                Player = new SoundPlayer(Voices, null, Effects, Ambience);
                Book = ScriptableObject.CreateInstance<SoundBook>();
                throw;
            }
            // Cameras come and go with their scenes, and two are loaded while the yard opens over a flight.
            var ears = new GameObject("Ears");
            ears.SetActive(false);
            _ears = ears.AddComponent<AudioListener>();
            _ears.enabled = false;
            ears.SetActive(true);
            UnityEngine.Object.DontDestroyOnLoad(ears);
            SceneManager.sceneLoaded -= ListenAfterLoad;
            SceneManager.sceneLoaded += ListenAfterLoad;
            SceneManager.sceneUnloaded -= ListenAfterUnload;
            SceneManager.sceneUnloaded += ListenAfterUnload;
        }

        private static SoundBook LoadBook() => Resources.Load<SoundBook>(BookResource);

        private static void ListenAfterLoad(Scene scene, LoadSceneMode mode)
        {
            Listen();
        }

        private static void ListenAfterUnload(Scene scene)
        {
            Listen();
        }

        // The game's scenes have no ears of their own. One that does, such as a new scene in the editor, keeps them.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Listen()
        {
            if (_ears == null)
            {
                return;
            }
            var needed = true;
            foreach (var listener in UnityEngine.Object.FindObjectsByType<AudioListener>())
            {
                needed &= listener == _ears || !listener.isActiveAndEnabled;
            }
            _ears.enabled = needed;
        }

        private sealed class Volumes : IVolumeStore
        {
            public float Load(string group, float fallback)
            {
                return Preferences.Store.GetFloat(Preference + group, fallback);
            }

            public void Save(string group, float volume)
            {
                _unsaved = true;
            }
        }
    }
}
