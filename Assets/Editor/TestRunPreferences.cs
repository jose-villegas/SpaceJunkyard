using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Shared.Baiyuandian;
using Shared.Persistence;
using SpaceJunkyard.Presentation;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The game's saved settings and games are shared by every worktree and by the editor of the person at this machine.
    // So the whole run, the packages' tests too, keeps them in memory: each test starts as a new player, at the usual
    // size, and reads or changes nobody's settings or games. Until the run ends the real store refuses all work, so a test that reaches it
    // fails.
    [InitializeOnLoad]
    internal sealed class TestRunPreferences : ICallbacks
    {
        // Survives a domain reload, which forgets the store while the run goes on without starting again.
        private const string Isolated = "SpaceJunkyard.Tests.PreferencesIsolated";
        private static readonly MemoryPreferences Memory = new();
        // Whether the framework still runs tests. A cancelled run ends without any callback, so nothing else says so.
        private static readonly Func<bool> RunActive = FindRunActive();
        private static IPreferences _game;
        private static (bool Reduced, int Size, float? Dpi, float? Scale)? _ui;
        private static (PanelSettings Panel, RenderTexture Target)[] _targets;
        private static Action _restorePreview;

        static TestRunPreferences()
        {
            TestRunnerApi.RegisterTestCallback(new TestRunPreferences(), int.MaxValue);
            if (SessionState.GetBool(Isolated, false))
            {
                Use();
            }
        }

        internal static IPreferences Own => Memory;
        internal static bool IsRunActive => RunActive();

        internal static AsyncOperation OpenLauncher()
        {
            SkipIntro();
            return SceneManager.LoadSceneAsync(SceneNames.Launcher);
        }

        internal static void SkipIntro()
        {
            if (_restorePreview == null)
            {
                var previous = BaiyuandianIntro.EditorPreview;
                _restorePreview = () => BaiyuandianIntro.EditorPreview = previous;
                BaiyuandianIntro.EditorPreview = () => null;
            }
        }

        public void RunStarted(ITestAdaptor testsToRun)
        {
            if (Preferences.Store != Memory)
            {
                _game = Preferences.Store;
            }
            Use();
        }

        // Too early to put the editor's store back: the framework still cleans up. Watch does it, however the run ends.
        public void RunFinished(ITestResultAdaptor result)
        {
        }

        public void TestStarted(ITestAdaptor test)
        {
            if (!test.IsSuite)
            {
                Memory.Clear();
                GameStore.Use(new MemoryBackend());
                _ui = (UiMotion.Reduced, UiSize.Percent, UiSize.Dpi, UiSize.Scale);
                _targets ??= AssetDatabase.FindAssets("t:PanelSettings", new[] { "Assets" })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<PanelSettings>(AssetDatabase.GUIDToAssetPath(guid)))
                    .Where(panel => panel != null)
                    .Select(panel => (panel, panel.targetTexture)).ToArray();
            }
        }

        // Each test starts from the run's own store, whatever the one before left.
        public void TestFinished(ITestResultAdaptor result)
        {
            if (result.Test.IsSuite)
            {
                return;
            }
            if (Preferences.Store != Memory || !PlayerPreferences.Refused)
            {
                Debug.LogError($"{result.Test.FullName} left the real or another preferences store in place");
                Use();
            }
            RestoreUi();
            RestorePreview();
        }

        // A failed nested wait can skip the test's finally. Panel assets outlive the scene and its cameras.
        private static void RestoreUi()
        {
            if (_ui is not { } ui)
            {
                return;
            }
            _ui = null;
            UiMotion.Reduced = ui.Reduced;
            UiSize.Dpi = ui.Dpi;
            UiSize.Scale = ui.Scale;
            foreach (var (panel, target) in _targets)
            {
                // A destroyed texture compares equal to null but can still be assigned to the asset.
                if (panel != null && !ReferenceEquals(panel.targetTexture, target))
                {
                    panel.targetTexture = target;
                }
            }
            if (UiSize.Percent != ui.Size)
            {
                UiSize.Choose(ui.Size);
            }
        }

        // Once no run is going on, the editor gets its own store back before anyone plays. Cancel may leave the test's
        // Play Mode on, and the game saves as that ends, so not until then.
        internal static void Watch(bool runActive, bool playing)
        {
            if (!runActive && !playing)
            {
                PutBack();
            }
        }

        private static void RestorePreview()
        {
            _restorePreview?.Invoke();
            _restorePreview = null;
        }

        private static void Use()
        {
            Memory.Clear();
            GameStore.Use(new MemoryBackend());
            // Under a file nothing can be stored. A test that saves a design says where.
            Shipyard.Folder = Path.GetFullPath("ProjectSettings/ProjectVersion.txt");
            Preferences.Store = Memory;
            PlayerPreferences.Refused = true;
            SessionState.SetBool(Isolated, true);
            EditorApplication.update -= WatchEachFrame;
            EditorApplication.update += WatchEachFrame;
        }

        private static void PutBack()
        {
            RestoreUi();
            RestorePreview();
            _targets = null;
            EditorApplication.update -= WatchEachFrame;
            SessionState.EraseBool(Isolated);
            PlayerPreferences.Refused = false;
            GameStore.Use(null);
            Shipyard.Folder = null;
            // After a domain reload the editor's own store is a new one.
            Preferences.Store = _game ?? new PlayerPreferences();
            _game = null;
        }

        private static void WatchEachFrame()
        {
            Watch(RunActive(), EditorApplication.isPlaying);
        }

        // The test framework is pinned; its runner keeps this to itself.
        private static Func<bool> FindRunActive()
        {
            var method = typeof(TestRunnerApi).GetMethod("IsRunActive", BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
            {
                throw new InvalidOperationException("TestRunnerApi.IsRunActive is gone; tests would keep the editor's settings");
            }
            return (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), method);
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

            internal void Clear()
            {
                _values.Clear();
            }
        }
    }
}
