using System;
using Shared.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Both the launcher and a directly opened gameplay scene can be the first UI.
    internal static class GameLanguage
    {
        private const string Preference = "SpaceJunkyard.Language";
        private static LocalizationSettings _settings;
        private static Localizer _text;

        internal static ILanguageSelection Selection { get; private set; }

        internal static IDisposable Watch(Action<ILocalizer> refresh)
        {
            if (_text == null)
            {
                _settings = Resources.Load<LocalizationSettings>("GameLanguages");
                _text = new Localizer(LanguageSet.Load(_settings));
                Selection = new LanguageSelection(_text, new PreferredLanguage(Preference), DeviceLocale.Tag());
                LocalizerHost.Attach(_text);
                Application.quitting += Reset;
            }
            return LocalizerHost.Watch(refresh);
        }

        // Flights on full tanks. Too little for the first still gets a ship to its pocket, with a stop to refuel.
        internal static string Flights(this ILocalizer text, int flights)
        {
            return flights > 0 ? $"{flights}" : text.Format("yard.less", "n", 1);
        }

        internal static void ApplyFont(VisualElement element, Language language)
        {
            // UI Toolkit reads a FontDefinition, independently of TMP's fallback list.
            foreach (var face in _settings.Fonts)
            {
                if (language.Fonts.Count > 0 && face.Id == language.Fonts[0])
                {
                    element.style.unityFontDefinition = FontDefinition.FromFont(face.Font);
                    return;
                }
            }
            element.style.unityFontDefinition = StyleKeyword.Null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Application.quitting -= Reset;
            _text?.Dispose();
            Selection = null;
            _text = null;
            _settings = null;
        }
    }
}
