using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Baiyuandian;
using Shared.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    [RequireComponent(typeof(UIDocument))]
    internal sealed partial class Launcher : MonoBehaviour
    {
        // A column of the language list where the pop-up is slim, margins included, in points: two fit, and the longest
        // names take two lines.
        private const float SlimColumn = 200;

        [SerializeField] private Camera _camera;
        [SerializeField] private Transform _ship;
        [SerializeField] private Transform _sky;
        [SerializeField] private BaiyuandianIntro _intro;

        private VisualElement _menu;
        private VisualElement _home;
        private VisualElement _sheet;
        private VisualElement _popup;
        private ScrollView _choices;
        private ScrollViewCarousel _carousel;
        private EdgeFades _fades;
        private Button _choice;
        private VisualElement _safe;
        // Which layout the pop-up's words were last measured in: usual, compact or slim.
        private int _measuredIn = -1;
        private bool _open;
        // Where Cancel arrives while the pop-up is open: the panel's root, as when nothing has focus.
        private VisualElement _keys;
        private IVisualElementScheduledItem _refit;
        private Button _close;
        private Button _play;
        private Button _settings;
        private Button _back;
        private Button _automatic;
        private SliderInt _effects;
        private SliderInt _ambience;
        private Button[] _sizes;
        private ChoiceRow _size;
        private ClayTouch _touch;
        private KeysInUse _keysInUse;
        private float _nextPreview;
        private IDisposable _language;

        private void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            _menu = root.Q("menu");
            ButtonLock.Set(_menu, _intro == null || !_intro.gameObject.activeInHierarchy);
            if (_intro != null)
            {
                _intro.Ended += RevealMenu;
            }
            _home = _menu.Q("home");
            _sheet = _menu.Q("sheet");
            _choice = _sheet.Q<Button>("language-choice");
            _popup = root.Q("language-popup");
            _choices = _popup.Q<ScrollView>("choices");
            _safe = _popup.Q("language-safe");
            // Several languages to a row where the screen is wide, but no more than the eye takes in at once.
            _carousel = new ScrollViewCarousel(_choices) { MostColumns = 4 };
            _close = _popup.Q<Button>("language-close");
            // A tree built again, or the same one enabled again, measures again and opens closed.
            _measuredIn = -1;
            _open = false;
            _popup.style.display = DisplayStyle.None;
            _sheet.SetEnabled(true);
            _sheet.style.opacity = StyleKeyword.Null;
            _refit = _safe.schedule.Execute(Refit);
            _refit.Pause();
            // The carousel brings a focused language to the middle itself.
            _fades = EdgeFades.Watch(_choices, false);
            _play = _home.Q<Button>("play");
            _settings = _home.Q<Button>("settings");
            _back = _sheet.Q<Button>("back");
            _effects = ShowVolume("effects", GameSound.Effects, ChangeEffects);
            _ambience = ShowVolume("ambience", GameSound.Ambience, ChangeAmbience);
            // The pop-up lies over the menu, not in it.
            _touch = new ClayTouch(root);
            _keysInUse = new KeysInUse(root);
            _play.clicked += Play;
            EnterQuestion(root);
            EnterGame();
            _settings.clicked += OpenSettings;
            _back.clicked += CloseSettings;
            _choice.clicked += OpenLanguages;
            _popup.RegisterCallback<ClickEvent>(CloseOnDim);
            _close.clicked += CloseLanguages;
            _safe.RegisterCallback<GeometryChangedEvent>(FitColumns);
            _menu.RegisterCallback<GeometryChangedEvent>(FrameShip);
            _sizes = UiSize.Choices.Select(AddSize).ToArray();
            _size = new ChoiceRow(_sheet.Q("sizes"), _sizes);
            MarkSize();
            // Auto first, then each language in its own name and script.
            _automatic = AddChoice(null);
            var entries = new List<VisualElement> { _automatic };
            _language = GameLanguage.Watch(Translate);
            foreach (var language in GameLanguage.Selection.Languages)
            {
                var button = AddChoice(language);
                button.text = language.Name;
                GameLanguage.ApplyFont(button, language);
                entries.Add(button);
            }
            _carousel.SetEntries(entries);
            ClayFaces.Dress(_choices);
            MarkSelection();
            CloseSettings();
            EnterCheats();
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
            LeaveCheats();
            if (_intro != null)
            {
                _intro.Ended -= RevealMenu;
            }
            _language.Dispose();
            _touch.Dispose();
            _keysInUse.Dispose();
            _effects.UnregisterValueChangedCallback(ChangeEffects);
            _ambience.UnregisterValueChangedCallback(ChangeAmbience);
            _menu.UnregisterCallback<GeometryChangedEvent>(FrameShip);
            _carousel.Dispose();
            _choices.Clear();
            _choice.clicked -= OpenLanguages;
            _popup.UnregisterCallback<ClickEvent>(CloseOnDim);
            _close.clicked -= CloseLanguages;
            ForgetKeys();
            _refit.Pause();
            _safe.UnregisterCallback<GeometryChangedEvent>(FitColumns);
            _size.Dispose();
            _sheet.Q("sizes").Clear();
            _play.clicked -= Play;
            LeaveGame();
            LeaveQuestion();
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
                GameStore.Flush();
            }
        }

        private void OnApplicationQuit()
        {
            GameStore.Flush();
        }

        private void RevealMenu()
        {
            ButtonLock.Set(_menu, true);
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
            button.AddToClassList(ButtonRole.Choice);
            return button;
        }

        // A tap on a language picks it and closes the pop-up.
        private void Choose(Language language)
        {
            var selection = GameLanguage.Selection;
            selection.Choose(language);
            selection.Save();
            // Auto and the explicit device language can have identical text.
            MarkSelection();
            CloseLanguages();
        }

        // Over Settings, with the choice across the middle and focused, so that keys go on from it.
        private void OpenLanguages()
        {
            _open = true;
            _popup.style.display = DisplayStyle.Flex;
            // Keys stay in the pop-up, and Settings doesn't show through around it. Clear rather than hidden, so that the
            // language button can take the keys back the moment the pop-up closes.
            ButtonLock.Set(_sheet, false);
            _sheet.style.opacity = 0;
            ForgetKeys();
            _keys = _popup.panel.visualTree;
            _keys.RegisterCallback<NavigationCancelEvent>(CloseOnCancel);
            var chosen = Chosen();
            _carousel.Centre(chosen);
            _carousel.Entries[chosen].Focus();
            _fades.Refresh();
        }

        private void CloseLanguages()
        {
            if (!_open)
            {
                return;
            }
            _open = false;
            ForgetKeys();
            _popup.style.display = DisplayStyle.None;
            ButtonLock.Set(_sheet, true);
            _sheet.style.opacity = StyleKeyword.Null;
            _choice.Focus();
        }

        // Only a tap on the dim itself, not on the languages or between them.
        private void CloseOnDim(ClickEvent evt)
        {
            if (evt.target == _popup)
            {
                CloseLanguages();
            }
        }

        // Cancel, from a language or from the root once a tap between languages has taken the focus away.
        private void CloseOnCancel(NavigationCancelEvent evt)
        {
            if (!_open)
            {
                return;
            }
            CloseLanguages();
            evt.StopPropagation();
        }

        private void ForgetKeys()
        {
            _keys?.UnregisterCallback<NavigationCancelEvent>(CloseOnCancel);
            _keys = null;
        }

        // The safe area marks itself compact or slim once laid out, as on a phone or at a larger size, where the languages
        // take smaller words. They are measured again once those words are styled.
        private void FitColumns(GeometryChangedEvent evt)
        {
            var layout = _safe.ClassListContains("slim") ? 2 : _safe.ClassListContains("compact") ? 1 : 0;
            if (layout == _measuredIn)
            {
                return;
            }
            _measuredIn = layout;
            // Once, after however many changes this frame.
            _refit.ExecuteLater(0);
        }

        private void Refit()
        {
            _carousel.EntryWidth = _measuredIn == 2 ? SlimColumn : 0;
            _carousel.Relayout();
        }

        private int Chosen()
        {
            var entries = _carousel.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                if (entries[i].userData == GameLanguage.Selection.Choice)
                {
                    return i;
                }
            }
            return 0;
        }

        private Button AddSize(int percent)
        {
            var button = new Button(() => ChooseSize(percent))
            {
                name = $"size-{percent}", userData = percent, usageHints = UsageHints.DynamicColor
            };
            button.AddToClassList(ButtonRole.Choice);
            _sheet.Q("sizes").Add(button);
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
                button.EnableInClassList("selected", (int)button.userData == UiSize.Percent);
            }
            _size.Choose(Array.IndexOf(UiSize.Choices, UiSize.Percent));
        }

        // The chosen language is marked in the list, and its button in Settings shows it in its own name and script.
        private void MarkSelection()
        {
            // The first translation comes before the languages are listed.
            if (_carousel.Entries.Count == 0)
            {
                return;
            }
            var choice = GameLanguage.Selection.Choice;
            foreach (var button in _carousel.Entries)
            {
                button.EnableInClassList("selected", button.userData == choice);
            }
            _choice.text = ((TextElement)_carousel.Entries[Chosen()]).text;
            if (choice == null)
            {
                // Auto reads in the language of the menu.
                _choice.style.unityFontDefinition = StyleKeyword.Null;
            }
            else
            {
                GameLanguage.ApplyFont(_choice, choice);
            }
        }

        private void Translate(ILocalizer text)
        {
            GameLanguage.ApplyFont(_menu, text.Language);
            GameLanguage.ApplyFont(_popup, text.Language);
            GameLanguage.ApplyFont(_card, text.Language);
            ShowQuestion();
            ShowGame();
            _settings.text = text.Get("menu.settings");
            _sheet.Q<Label>("heading").text = text.Get("menu.settings");
            _sheet.Q<Label>("effects-label").text = text.Get("menu.effects");
            _sheet.Q<Label>("ambience-label").text = text.Get("menu.ambience");
            _sheet.Q<Label>("language").text = text.Get("menu.language");
            _popup.Q<Label>("language-title").text = text.Get("menu.language");
            _close.text = text.Get("menu.back");
            _sheet.Q<Label>("size-label").text = text.Get("menu.size");
            foreach (var button in _sizes)
            {
                button.text = text.Format("menu.percent", "n", (int)button.userData);
            }
            _automatic.text = text.Get("menu.auto");
            _back.text = text.Get("menu.back");
            MarkSelection();
            // Auto in another language takes another width, and the list may regroup and reach further.
            _carousel.Relayout();
            _fades.Refresh();
        }

        private void OpenSettings()
        {
            _home.style.display = DisplayStyle.None;
            _sheet.style.display = DisplayStyle.Flex;
        }

        private void CloseSettings()
        {
            _sheet.style.display = DisplayStyle.None;
            _home.style.display = DisplayStyle.Flex;
            GameSound.SaveVolumes();
        }
    }
}
