using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    [RequireComponent(typeof(UIDocument))]
    internal sealed partial class Launcher : MonoBehaviour
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Transform _ship;
        [SerializeField] private Transform _sky;

        private VisualElement _menu;
        private VisualElement _home;
        private Button _play;
        private Button _settings;
        private SettingsScreen _settingsScreen;
        private ClayTouch _touch;
        private IDisposable _language;

        private void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            _menu = root.Q("menu");
            ButtonLock.Set(_menu, true);
            _home = _menu.Q("home");
            _play = _home.Q<Button>("play");
            _settings = _home.Q<Button>("settings");
            // The settings lie over the menu, not in it.
            _touch = new ClayTouch(root, gameObject.scene);
            _settingsScreen = new SettingsScreen(root);
            _settingsScreen.Closed += ShowHome;
            _play.clicked += Play;
            EnterGame();
            _settings.clicked += OpenSettings;
            _menu.RegisterCallback<GeometryChangedEvent>(FrameShip);
            EnterQuestion(root);
            _language = GameLanguage.Watch(Translate);
            ShowHome();
            EnterCheats();
        }

        private void OnDisable()
        {
            LeaveCheats();
            _language.Dispose();
            _touch.Dispose();
            _menu.UnregisterCallback<GeometryChangedEvent>(FrameShip);
            _play.clicked -= Play;
            LeaveGame();
            LeaveQuestion();
            _settings.clicked -= OpenSettings;
            _settingsScreen.Dispose();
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

        private void FrameShip(GeometryChangedEvent evt)
        {
            var aspect = _camera.aspect;
            var height = 2.01f * _camera.orthographicSize;
            _sky.localScale = new Vector3(height * aspect, height, 1);
            _ship.localScale = Vector3.one * (0.88f * Mathf.Min(1f, aspect / 1.85f));
            _ship.position = _camera.transform.right * (0.32f * _camera.orthographicSize * aspect);
        }

        private void Translate(ILocalizer text)
        {
            GameLanguage.ApplyFont(_menu, text.Language);
            _question.Refresh(text.Language);
            ShowGame();
            _settings.text = text.Get("menu.settings");
        }

        private void OpenSettings()
        {
            // Nothing opens over the settings by itself.
            _wanted = Way.None;
            _home.style.display = DisplayStyle.None;
            _settingsScreen.Open();
        }

        private void ShowHome()
        {
            _home.style.display = DisplayStyle.Flex;
        }
    }
}
