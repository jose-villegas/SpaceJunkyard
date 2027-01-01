using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
// The simulated screen and platform, so that the Device Simulator shows what a phone would.
using Application = UnityEngine.Device.Application;
using Screen = UnityEngine.Device.Screen;

namespace SpaceJunkyard.Presentation.App
{
    // How big the panels are drawn: as laid out for the screen, but never so small that a finger misses a button, and then
    // as much bigger as the player asks.
    internal static class UiSize
    {
        // The smallest button of any panel, in its points, and the least a finger needs on a phone: 48 dp, which Apple
        // calls 44 points. A dp is a 160th of an inch.
        internal const float SmallestButton = 44;
        internal const float FingerDp = 48;
        private const string Preference = "SpaceJunkyard.UiSize";
        // Apple's 3x screens have 400 dots or more to the inch, its 2x screens 326 or fewer.
        private const float SharpestDpi = 400;

        internal static readonly int[] Choices = { 100, 115, 130 };
        private static readonly Dictionary<PanelSettings, float> Own = new();
        private static readonly List<PanelSettings> Panels = new();

        internal static int Percent { get; private set; } = 100;
        // Dots per inch of a phone or tablet that a test or a capture stands in for.
        internal static float? Dpi { get; set; }
        // Pixels for each point of the platform on a phone or tablet that a test stands in for.
        internal static float? Scale { get; set; }
        // Pixels for each of Apple's points, which its controls need 44 of: two, or three on the sharpest iPhones. Other
        // platforms count in dp, which the finger size already covers.
        internal static float PlatformScale => Scale ?? (Application.platform == RuntimePlatform.IPhonePlayer
            ? Screen.dpi >= SharpestDpi ? 3 : 2
            : 0);
        // Dots per inch of a touch screen. A desktop gets 0, as its mouse needs no buttons the size of a finger.
        internal static float TouchDpi => Dpi ?? (Application.isMobilePlatform ? Screen.dpi : 0);

        // Saved at once, like the language.
        internal static void Choose(int percent)
        {
            Percent = Array.IndexOf(Choices, percent) >= 0 ? percent : 100;
            Preferences.Store.SetInt(Preference, Percent);
            Preferences.Store.Save();
            Apply();
        }

        // Pixels for each point of the panel on a screen of this size and density, and with this many pixels for each point
        // of its platform. The smallest button is as many of the platform's points as of the panel's.
        internal static float PixelsPerPoint(PanelSettings settings, Vector2 screen, float dpi, float platform, int percent)
        {
            var finger = dpi > 0 ? dpi / 160 * FingerDp / SmallestButton : 0;
            return Mathf.Max(Usual(settings, screen), Mathf.Max(finger, platform)) * percent / 100;
        }

        // What the panel settings alone give, as UI Toolkit works it out.
        private static float Usual(PanelSettings settings, Vector2 screen)
        {
            if (settings.scaleMode != PanelScaleMode.ScaleWithScreenSize)
            {
                return 1;
            }
            var ratio = screen / (Vector2)settings.referenceResolution;
            return settings.screenMatchMode switch
            {
                PanelScreenMatchMode.Expand => Mathf.Min(ratio.x, ratio.y),
                PanelScreenMatchMode.Shrink => Mathf.Max(ratio.x, ratio.y),
                _ => Mathf.Lerp(ratio.x, ratio.y, Mathf.Clamp01(settings.match))
            };
        }

        // Every frame, so it makes no garbage.
        internal static void Apply()
        {
            Panels.RemoveAll(settings => settings == null);
            foreach (var settings in Panels)
            {
                var texture = settings.targetTexture;
                var screen = texture != null ? new Vector2(texture.width, texture.height) : new Vector2(Screen.width, Screen.height);
                var usual = Usual(settings, screen);
                if (usual <= 0)
                {
                    continue;
                }
                var scale = Own[settings] * PixelsPerPoint(settings, screen, TouchDpi, PlatformScale, Percent) / usual;
                if (Mathf.Abs(settings.scale - scale) > 1e-4f)
                {
                    settings.scale = scale;
                }
            }
        }

        private static void Find(Scene scene, LoadSceneMode mode)
        {
            foreach (var document in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
            {
#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
                // The cheat menu follows the size itself.
                if (Shared.Cheats.CheatMenu.Owns(document))
                {
                    continue;
                }
#endif
                Track(document.panelSettings);
            }
            Apply();
        }

        internal static void Track(PanelSettings settings, PanelSettings original = null)
        {
            if (settings != null && Own.TryAdd(settings, original != null ? Own.GetValueOrDefault(original, original.scale) : settings.scale))
            {
                Panels.Add(settings);
            }
        }

        // The panel settings are shared assets. In the editor they get their own size back after Play Mode.
        private static void Restore()
        {
            foreach (var (settings, scale) in Own)
            {
                if (settings != null)
                {
                    settings.scale = scale;
                }
            }
            Own.Clear();
            Panels.Clear();
            SceneManager.sceneLoaded -= Find;
        }

        internal static void Begin()
        {
            Restore();
            Dpi = null;
            var saved = Preferences.Store.GetInt(Preference, 100);
            Percent = Array.IndexOf(Choices, saved) >= 0 ? saved : 100;
            SceneManager.sceneLoaded += Find;
            var keeper = new GameObject("UI size");
            keeper.hideFlags = HideFlags.HideInHierarchy;
            keeper.AddComponent<Keeper>();
            UnityEngine.Object.DontDestroyOnLoad(keeper);
        }

        // Follows turns of the phone, new windows and render targets every frame.
        private sealed class Keeper : MonoBehaviour
        {
            // The first scene, which the editor may keep from before Play Mode without loading it again.
            private void Start()
            {
                Find(SceneManager.GetActiveScene(), LoadSceneMode.Single);
            }

            private void Update()
            {
                Apply();
            }

            private void OnDestroy()
            {
                Restore();
            }
        }
    }
}
