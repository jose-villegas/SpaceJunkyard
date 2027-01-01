using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    internal enum LoadingStep
    {
        SaveFile, PartTables, Ships, Backdrop, Sound, WayIn, RunningGame, OwnSave, Design, Delete
    }

    internal enum LoadingEffect
    {
        None, OneSecond, FiveSeconds, Never, Fails
    }

    internal static class LoadingSteps
    {
        internal const string RefusedWrite = "Storage refused by the loading cheat.";
        private const string Prefix = "loading.cheat.";
        private const string LoadingArgument = "-loading";
        private const string FreshArgument = "-fresh";
        private const string All = "all";
        private const double LongDelay = 5;

        private static readonly Dictionary<LoadingStep, LoadingEffect> Overrides = new();
        internal static readonly LoadingStep[] Steps = (LoadingStep[])Enum.GetValues(typeof(LoadingStep));
        private static readonly string[] Names =
            { "save", "parts", "ships", "backdrop", "sound", "way-in", "running-game", "own-save", "design", "delete" };
        private static readonly string[] Effects = { "none", "1s", "5s", "never", "fails" };
        private static IPreferences _previousStore;
        private static SessionPreferences _freshStore;

        internal static Func<double> Clock { private get; set; } = RealTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Overrides.Clear();
            Clock = RealTime;
            if (_freshStore != null && ReferenceEquals(Preferences.Store, _freshStore))
            {
                Preferences.Store = _previousStore;
            }
            _freshStore = null;
            _previousStore = null;
            GameStore.EndFresh();
        }

        internal static void Begin()
        {
            if (!Debug.isDebugBuild)
            {
                return;
            }
            var args = Environment.GetCommandLineArgs();
            var fresh = args.Contains(FreshArgument);
            if (fresh)
            {
                GameStore.UseFresh();
                _previousStore = Preferences.Store;
                Preferences.Store = _freshStore = new SessionPreferences();
            }
            var loading = Array.IndexOf(args, LoadingArgument);
            if (loading >= 0 && loading + 1 < args.Length)
            {
                ReadOverrides(args[loading + 1]);
            }
            var active = Steps.Where(step => Chosen(step) != LoadingEffect.None)
                .Select(step => $"{Names[(int)step]}={Effects[(int)Chosen(step)]}");
            Debug.Log($"Loading cheats: {string.Join(", ", active.DefaultIfEmpty(Effects[0]))}; fresh: {fresh}");
        }

        internal static LoadingEffect Chosen(LoadingStep step)
        {
            if (Overrides.TryGetValue(step, out var effect))
            {
                return effect;
            }
            var value = Preferences.Store.GetInt(Prefix + step, 0);
            return (uint)value < Effects.Length ? (LoadingEffect)value : LoadingEffect.None;
        }

        internal static void Choose(LoadingStep step, LoadingEffect effect)
        {
            Set(step, effect);
            Preferences.Store.Save();
        }

        internal static void ChooseAll(LoadingEffect effect)
        {
            foreach (var step in Steps)
            {
                Set(step, effect);
            }
            Preferences.Store.Save();
        }

        internal static async Task<T> Read<T>(LoadingStep step, Func<Task<T>> work, T failed, CancellationToken token)
        {
            if (!await Before(step, token))
            {
                return failed;
            }
            return await work();
        }

        internal static async Task<bool> Before(LoadingStep step, CancellationToken token = default)
        {
            if (!Debug.isDebugBuild)
            {
                return true;
            }
            await Wait(step, Chosen(step), token);
            if (Chosen(step) != LoadingEffect.Fails)
            {
                return true;
            }
            Debug.LogWarning($"Loading cheat failed: {step}");
            return false;
        }

        internal static async Task<T> Write<T>(LoadingStep step, Func<Task<T>> write, T failed)
        {
            var exit = Application.exitCancellationToken;
            var effect = Debug.isDebugBuild ? Chosen(step) : LoadingEffect.None;
            if (effect == LoadingEffect.Fails)
            {
                return failed;
            }
            var result = await write();
            if (effect != LoadingEffect.None)
            {
                await Wait(step, effect, exit);
            }
            return result;
        }

        private static double RealTime() => Time.realtimeSinceStartupAsDouble;

        private static void Set(LoadingStep step, LoadingEffect effect)
        {
            Overrides.Remove(step);
            Preferences.Store.SetInt(Prefix + step, (int)effect);
        }

        private static async Task Wait(LoadingStep step, LoadingEffect effect, CancellationToken token)
        {
            var until = effect switch
            {
                LoadingEffect.OneSecond => Clock() + 1,
                LoadingEffect.FiveSeconds => Clock() + LongDelay,
                LoadingEffect.Never => double.PositiveInfinity,
                _ => double.NegativeInfinity
            };
            while (Clock() < until && Chosen(step) == effect)
            {
                await Awaitable.NextFrameAsync(token);
            }
            token.ThrowIfCancellationRequested();
        }

        private static void ReadOverrides(string text)
        {
            foreach (var assignment in text.Split(','))
            {
                var pair = assignment.Split('=');
                if (pair.Length != 2 || Array.IndexOf(Effects, pair[1]) is < 0)
                {
                    Debug.LogWarning($"Unknown loading choice: {assignment}");
                    continue;
                }
                var effect = (LoadingEffect)Array.IndexOf(Effects, pair[1]);
                foreach (var step in Steps.Where(step => pair[0] == All || pair[0] == Names[(int)step]))
                {
                    Overrides[step] = effect;
                }
            }
        }
    }
}
