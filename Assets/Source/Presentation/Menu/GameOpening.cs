using System;
using System.Collections;
using System.Threading;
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

        // Even after another try. Nothing can be built or flown then.
        internal static bool PartsFailed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            begun = false;
            skipStudio = false;
            PartsFailed = false;
        }

        // Development startup routes can bypass the studio before Unity loads the first scene.
        internal static void SkipStudio() => skipStudio = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BeforeFirstScene()
        {
            LoadingSteps.Begin();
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

        // The menu shows its first picture without the parts and the clips, and loads them behind it.
        private static void OpenLauncher()
        {
            BeginGame(false);
            LoadLauncher();
        }

        internal static IEnumerator LoadParts(CancellationToken token)
        {
            PartsFailed = false;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var allowed = LoadingSteps.Before(LoadingStep.PartTables, token);
                while (!allowed.IsCompleted)
                {
                    yield return null;
                }
                if (allowed.IsCompletedSuccessfully && allowed.Result)
                {
                    yield return Run(PartLibrary.LoadLater());
                    if (PartLibrary.Loaded)
                    {
                        yield break;
                    }
                }
                yield return null;
            }
            PartsFailed = true;
        }

        internal static async void LoadSound()
        {
            try
            {
                if (await LoadingSteps.Before(LoadingStep.Sound, Application.exitCancellationToken))
                {
                    StartStep(GameSound.LoadLater);
                }
            }
            catch (OperationCanceledException)
            {
                // The app is closing.
            }
        }

        // A game-owned loading delay can hold this operation's activation without changing the intro.
        internal static AsyncOperation LoadLauncher()
        {
            return SceneManager.LoadSceneAsync(SceneNames.Launcher);
        }

        // Every other scene needs all of it from its first moment.
        private static void BeginGame(bool whole = true)
        {
            if (begun)
            {
                return;
            }
            begun = true;
            StartStep(FacePictures.Begin);
            StartStep(PictureQuality.Apply);
            StartStep(UiSize.Begin);
            LoadingSign.Begin();
            StartStep(GameHaptics.Begin);
            StartStep(whole ? GameSound.Begin : GameSound.BeginSilent);
            if (whole)
            {
                StartStep(PartLibrary.LoadOnce);
            }
        }

        // What goes wrong ends this step and none after it.
        private static IEnumerator Run(IEnumerator step)
        {
            while (true)
            {
                try
                {
                    if (!step.MoveNext())
                    {
                        yield break;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    yield break;
                }
                yield return step.Current;
            }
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
