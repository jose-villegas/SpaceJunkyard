using System;
using System.Linq;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    // Volumes, UI size and language, over any screen whose layout holds Settings.uxml as "settings-screen". The screen opens
    // it, and hears when the player goes back.
    internal sealed class SettingsScreen : IDisposable
    {
        private readonly VisualElement _screen;
        private readonly Button _back;
        private readonly VolumeSteps _effects;
        private readonly VolumeSteps _ambience;
        private readonly VisualElement _row;
        private readonly Button[] _sizes;
        private readonly ChoiceRow _size;
        private readonly LanguageList _languages;
        private readonly IDisposable _language;

        // Saved and out of sight.
        internal event Action Closed;

        internal VisualElement Sheet { get; }
        internal VisualElement Popup => _languages.Popup;

        internal SettingsScreen(VisualElement root)
        {
            _screen = root.Q("settings-screen");
            // Over the whole screen, which still hears every tap beside what is shown.
            _screen.StretchToParentSize();
            _screen.pickingMode = PickingMode.Ignore;
            Sheet = _screen.Q("sheet");
            Sheet.style.display = DisplayStyle.None;
            _back = Sheet.Q<Button>("back");
            _back.clicked += Close;
            _effects = new VolumeSteps(Sheet.Q("effects"), GameSound.Effects);
            _ambience = new VolumeSteps(Sheet.Q("ambience"), GameSound.Ambience);
            _row = Sheet.Q("sizes");
            _sizes = UiSize.Choices.Select(AddSize).ToArray();
            _size = new ChoiceRow(_row, _sizes);
            MarkSize();
            _languages = new LanguageList(_screen.Q("language-popup"), Sheet);
            _language = GameLanguage.Watch(Translate);
            _languages.Fill();
        }

        public void Dispose()
        {
            _language.Dispose();
            _languages.Dispose();
            _effects.Dispose();
            _ambience.Dispose();
            _size.Dispose();
            _row.Clear();
            _back.clicked -= Close;
            GameSound.SaveVolumes();
        }

        internal void Open()
        {
            Sheet.style.display = DisplayStyle.Flex;
        }

        // Returns what puts the volumes back as they are now.
        internal Action RememberVolumes()
        {
            var (effects, ambience) = (_effects.Value, _ambience.Value);
            return () => (_effects.Value, _ambience.Value) = (effects, ambience);
        }

        private void Close()
        {
            Sheet.style.display = DisplayStyle.None;
            GameSound.SaveVolumes();
            Closed?.Invoke();
        }

        private Button AddSize(int percent)
        {
            var button = new Button(() => ChooseSize(percent))
            {
                name = $"size-{percent}", userData = percent, usageHints = UsageHints.DynamicColor
            };
            button.AddToClassList(ButtonRole.Choice);
            _row.Add(button);
            return button;
        }

        // Bigger buttons and words everywhere, saved at once.
        private void ChooseSize(int percent)
        {
            UiSize.Choose(percent);
            MarkSize();
        }

        private void MarkSize()
        {
            foreach (var button in _sizes)
            {
                ButtonRole.Mark(button, "selected", (int)button.userData == UiSize.Percent);
            }
            _size.Choose(Array.IndexOf(UiSize.Choices, UiSize.Percent));
        }

        private void Translate(ILocalizer text)
        {
            GameLanguage.ApplyFont(_screen, text.Language);
            Sheet.Q<Label>("heading").text = text.Get("menu.settings");
            Sheet.Q<Label>("effects-label").text = text.Get("menu.effects");
            Sheet.Q<Label>("ambience-label").text = text.Get("menu.ambience");
            Sheet.Q<Label>("language").text = text.Get("menu.language");
            Sheet.Q<Label>("size-label").text = text.Get("menu.size");
            foreach (var button in _sizes)
            {
                button.text = text.Format("menu.percent", "n", (int)button.userData);
            }
            _back.text = text.Get("menu.back");
            _languages.Translate(text);
        }
    }
}
