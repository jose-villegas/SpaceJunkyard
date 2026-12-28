using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // An empty panel with the theme of the game, for one part of a screen without its scene.
    internal sealed class BarePanel : IDisposable
    {
        private readonly PanelSettings _settings = ScriptableObject.CreateInstance<PanelSettings>();
        private readonly GameObject _holder = new("Bare panel");

        internal VisualElement Root { get; }

        internal BarePanel()
        {
            _settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:ThemeStyleSheet", new[] { "Assets" }).First()));
            var document = _holder.AddComponent<UIDocument>();
            document.panelSettings = _settings;
            Root = document.rootVisualElement;
        }

        public void Dispose()
        {
            UnityEngine.Object.DestroyImmediate(_holder);
            UnityEngine.Object.DestroyImmediate(_settings);
        }
    }
}
