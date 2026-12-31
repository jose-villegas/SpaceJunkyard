using System;
using Shared.Baiyuandian;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceJunkyard.Presentation.Menu
{
    internal static class GameOpening
    {
        private const string StudioScene = "Packages/com.sharedkit.baiyuandian/Runtime/Studio.unity";
        private static bool begun;
        private static bool skipStudio;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            begun = false;
            skipStudio = false;
        }

        // Development startup routes can bypass the studio before Unity loads the first scene.
        internal static void SkipStudio() => skipStudio = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BeforeFirstScene()
        {
            // Entities still creates its default world at startup. Direct entry initializes
            // the game before Awake and OnEnable in the first gameplay scene.
            if (skipStudio || SceneManager.GetActiveScene().path != StudioScene)
            {
                BeginGame();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AfterFirstScene()
        {
            if (skipStudio || SceneManager.GetActiveScene().path != StudioScene)
            {
                return;
            }
            AfterStudio(OpenLauncher);
        }

        internal static void AfterStudio(Action open)
        {
            void OpenWhenFinished()
            {
                StudioOpening.FinishedChanged -= OpenWhenFinished;
                open();
            }

            StudioOpening.FinishedChanged += OpenWhenFinished;
            if (StudioOpening.Finished)
            {
                OpenWhenFinished();
            }
        }

        private static void OpenLauncher()
        {
            BeginGame();
            LoadLauncher();
        }

        // A game-owned loading delay can hold this operation's activation without changing the intro.
        internal static AsyncOperation LoadLauncher()
        {
            return SceneManager.LoadSceneAsync(SceneNames.Launcher);
        }

        private static void BeginGame()
        {
            if (begun)
            {
                return;
            }
            begun = true;
            StartStep(FacePictures.Begin);
            StartStep(PictureQuality.Apply);
            StartStep(UiSize.Begin);
            StartStep(GameHaptics.Begin);
            StartStep(GameSound.Begin);
            StartStep(PartLibrary.LoadOnce);
        }

        private static void StartStep(Action start)
        {
            try
            {
                start();
            }
            catch (Exception exception)
            {
                // Before startup was collected here, Unity ran each initializer independently.
                Debug.LogException(exception);
            }
        }
    }
}
