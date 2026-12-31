using System;
using System.Linq;
using SpaceJunkyard.Presentation.UI.Controls;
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

        // A phone has two or three pixels to a point, and words and layout are rounded to those.
        internal BarePanel(float pixels = 1)
        {
            _settings.scale = pixels;
            _settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:ThemeStyleSheet", new[] { "Assets" }).First()));
            var document = _holder.AddComponent<UIDocument>();
            document.panelSettings = _settings;
            Root = document.rootVisualElement;
        }

        // What a fold needs: a safe area around it, and an icon with a face for each state.
        internal (VisualElement Host, Button Icon) AddFold()
        {
            var area = new SafeArea();
            var host = new VisualElement();
            host.AddToClassList("fold");
            var icon = new Button();
            icon.AddToClassList("fold-icon");
            foreach (var name in new[] { "closed-face", "open-face" })
            {
                var face = new VisualElement();
                face.AddToClassList(name);
                icon.Add(face);
            }
            host.Add(icon);
            area.Add(host);
            Root.Add(area);
            return (host, icon);
        }

        public void Dispose()
        {
            UnityEngine.Object.DestroyImmediate(_holder);
            UnityEngine.Object.DestroyImmediate(_settings);
        }
    }
}
