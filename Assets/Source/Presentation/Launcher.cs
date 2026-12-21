using System;
using Shared.Baiyuandian;
using Shared.Localization;
using Shared.Sound;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    [RequireComponent(typeof(UIDocument))]
    internal sealed class Launcher : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Transform _ship;
        [SerializeField] private Transform _sky;
        [SerializeField] private BaiyuandianIntro _intro;

        private VisualElement _menu;
        private VisualElement _home;
        private VisualElement _sheet;
        private ScrollView _choices;
        private EdgeFades _fades;
        private Button _play;
        private Button _settings;
        private Button _back;
        private Button _automatic;
        private SliderInt _effects;
        private SliderInt _ambience;
        private ButtonTaps _taps;
        private float _nextPreview;
        private IDisposable _language;

        private void OnEnable()
        {
            _menu = GetComponent<UIDocument>().rootVisualElement.Q("menu");
            _menu.SetEnabled(_intro == null || !_intro.gameObject.activeInHierarchy);
            if (_intro != null)
            {
                _intro.Ended += RevealMenu;
            }
            _home = _menu.Q("home");
            _sheet = _menu.Q("sheet");
            _choices = _sheet.Q<ScrollView>("choices");
            _fades = EdgeFades.Watch(_choices);
            _play = _home.Q<Button>("play");
            _settings = _home.Q<Button>("settings");
            _back = _sheet.Q<Button>("back");
            _effects = ShowVolume("effects", GameSound.Effects, ChangeEffects);
            _ambience = ShowVolume("ambience", GameSound.Ambience, ChangeAmbience);
            _taps = new ButtonTaps(_menu, GameSound.Tap);
            _play.clicked += Play;
            _settings.clicked += OpenSettings;
            _back.clicked += CloseSettings;
            _menu.RegisterCallback<GeometryChangedEvent>(FrameShip);
            _automatic = AddChoice(null);
            foreach (var percent in UiSize.Choices)
            {
                _sheet.Q("sizes").Add(new Button(() => ChooseSize(percent)) { name = $"size-{percent}", userData = percent });
            }
            MarkSize();
            _language = GameLanguage.Watch(Translate);
            foreach (var language in GameLanguage.Selection.Languages)
            {
                var button = AddChoice(language);
                button.text = language.Name;
                GameLanguage.ApplyFont(button, language);
            }
            MarkSelection();
            CloseSettings();
        }

        private void Start()
        {
            // A skipped intro deactivates in Awake without raising Ended.
            if (_intro == null || !_intro.isActiveAndEnabled)
            {
                RevealMenu();
            }
        }

        private void OnDisable()
        {
            if (_intro != null)
            {
                _intro.Ended -= RevealMenu;
            }
            _language.Dispose();
            _taps.Dispose();
            _effects.UnregisterValueChangedCallback(ChangeEffects);
            _ambience.UnregisterValueChangedCallback(ChangeAmbience);
            _menu.UnregisterCallback<GeometryChangedEvent>(FrameShip);
            _choices.Clear();
            _sheet.Q("sizes").Clear();
            _play.clicked -= Play;
            _settings.clicked -= OpenSettings;
            _back.clicked -= CloseSettings;
            GameSound.SaveVolumes();
        }

        // The system may end a paused app without another word.
        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                GameSound.SaveVolumes();
            }
        }

        private void RevealMenu()
        {
            _menu.SetEnabled(true);
            // Leaves the studio intro its silence. Other scenes carry on with the same ambience.
            GameSound.StartAmbience();
        }

        private SliderInt ShowVolume(string name, string group, EventCallback<ChangeEvent<int>> change)
        {
            var slider = _sheet.Q<SliderInt>(name);
            slider.SetValueWithoutNotify(Mathf.RoundToInt(GameSound.Player.GetVolume(group) * slider.highValue));
            slider.RegisterValueChangedCallback(change);
            return slider;
        }

        private void ChangeEffects(ChangeEvent<int> evt)
        {
            GameSound.Player.SetVolume(GameSound.Effects, (float)evt.newValue / _effects.highValue);
            // Lets you hear how loud that is, without a rattle on a quick drag. The ambience is already playing.
            if (Time.unscaledTime >= _nextPreview)
            {
                _nextPreview = Time.unscaledTime + 0.03f;
                GameSound.Tap();
            }
        }

        private void ChangeAmbience(ChangeEvent<int> evt)
        {
            GameSound.Player.SetVolume(GameSound.Ambience, (float)evt.newValue / _ambience.highValue);
        }

        private void FrameShip(GeometryChangedEvent evt)
        {
            var aspect = _camera.aspect;
            var height = 2.01f * _camera.orthographicSize;
            _sky.localScale = new Vector3(height * aspect, height, 1);
            _ship.localScale = Vector3.one * (0.88f * Mathf.Min(1f, aspect / 1.85f));
            _ship.position = _camera.transform.right * (0.32f * _camera.orthographicSize * aspect);
        }

        private Button AddChoice(Language language)
        {
            var button = new Button(() => Choose(language)) { name = language?.Code ?? "auto", userData = language };
            _choices.Add(button);
            return button;
        }

        private void Choose(Language language)
        {
            var selection = GameLanguage.Selection;
            selection.Choose(language);
            selection.Save();
            // Auto and the explicit device language can have identical text.
            MarkSelection();
        }

        // Bigger buttons and words everywhere, saved at once.
        private void ChooseSize(int percent)
        {
            UiSize.Choose(percent);
            MarkSize();
        }

        private void MarkSize()
        {
            foreach (var button in _sheet.Q("sizes").Children())
            {
                button.EnableInClassList("selected", (int)button.userData == UiSize.Percent);
            }
        }

        private void MarkSelection()
        {
            foreach (var button in _choices.contentContainer.Children())
            {
                button.EnableInClassList("selected", button.userData == GameLanguage.Selection.Choice);
            }
        }

        private void Translate(ILocalizer text)
        {
            GameLanguage.ApplyFont(_menu, text.Language);
            _play.text = text.Get("menu.play");
            _settings.text = text.Get("menu.settings");
            _sheet.Q<Label>("heading").text = text.Get("menu.settings");
            _sheet.Q<Label>("effects-label").text = text.Get("menu.effects");
            _sheet.Q<Label>("ambience-label").text = text.Get("menu.ambience");
            _sheet.Q<Label>("language").text = text.Get("menu.language");
            _sheet.Q<Label>("size-label").text = text.Get("menu.size");
            foreach (var button in _sheet.Q("sizes").Query<Button>().ToList())
            {
                button.text = text.Format("menu.percent", "n", (int)button.userData);
            }
            _automatic.text = text.Get("menu.auto");
            _back.text = text.Get("menu.back");
            // Names in another language take another width, and the list may reach further.
            _fades.Refresh();
        }

        private void OpenSettings()
        {
            _home.style.display = DisplayStyle.None;
            _sheet.style.display = DisplayStyle.Flex;
            var selected = _choices.Q<Button>(className: "selected");
            selected.schedule.Execute(() => _choices.ScrollTo(selected));
        }

        private void CloseSettings()
        {
            _sheet.style.display = DisplayStyle.None;
            _home.style.display = DisplayStyle.Flex;
            GameSound.SaveVolumes();
        }

        private void Play()
        {
            _menu.SetEnabled(false);
            SceneManager.LoadSceneAsync("Shipyard");
        }
    }
}
