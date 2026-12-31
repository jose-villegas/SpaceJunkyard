using System;
using System.Threading.Tasks;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    // Continue, in front of a new game once the game has saved itself. The ships are made while the menu is shown.
    internal sealed partial class Launcher
    {
        [SerializeField] private ShipCatalog _catalog;
        [SerializeField] private Material _shipClay;
        [SerializeField] private GameObject _shipWing;
        [SerializeField, Tooltip("Flight deck, tail and radio, which every ship has.")] private GameObject[] _shipFittings;

        private Button _continue;
        private Label _reason;
        private StoredGame _stored;
        private FleetClay _fleet;
        private bool _continuing;
        // Nobody knows what is stored.
        private bool _unread;
        // It came back from the flight, which could not take it.
        private bool _refused;

        private static GameLoadSystem Loading =>
            Unity.Entities.World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<GameLoadSystem>();

        private void Update()
        {
            _fleet?.Update();
            if (_continuing && _fleet.Ready)
            {
                _continuing = false;
                Loading.Await(_fleet, _catalog);
                _fleet = null;
                SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            }
        }

        private void EnterGame()
        {
            GameStore.Catalog = _catalog;
            _continue = _home.Q<Button>("continue");
            _reason = _home.Q<Label>("continue-reason");
            _continue.clicked += Continue;
            _stored = null;
            _unsaved = _unread = _refused = false;
            ShowGame();
            _finding = FindGame();
        }

        private void LeaveGame()
        {
            _continue.clicked -= Continue;
            _continuing = false;
            _fleet?.Dispose();
            _fleet = null;
        }

        private async Task FindGame()
        {
            _stored = null;
            try
            {
                var stored = await GameStore.Auto.LoadAsync(_catalog);
                _refused = stored.Revision != null && stored.Revision == Loading?.Refused;
                if (_refused)
                {
                    GameStore.Auto.Refuse();
                }
                if (this == null || !isActiveAndEnabled)
                {
                    return;
                }
                if (stored.Detail != null)
                {
                    Debug.LogWarning($"The automatic save is {stored.State}: {stored.Detail}", this);
                }
                _stored = stored;
                _unread = stored.State == StoredState.Unknown;
                _fleet?.Dispose();
                _fleet = stored.Loadable && !_refused ? new FleetClay(stored.Save, Photograph, _catalog) { Revision = stored.Revision } : null;
                ShowGame();
                await CheckSaved();
            }
            catch (Exception problem)
            {
                Debug.LogException(problem, this);
                _unread = _stored == null;
                ShowGame();
            }
        }

        private Texture2D Photograph(ShipBlueprint design, Mesh clay)
        {
            return ShipPicture.Take(_camera, design, clay, _shipClay, _shipWing, _shipFittings);
        }

        // A game that cannot be loaded says why. Without any the menu is that of a new player.
        private void ShowGame()
        {
            var text = LocalizerHost.Current;
            if (_continue == null || text == null)
            {
                return;
            }
            var loadable = _stored is { Loadable: true };
            var reason = _stored == null ? null : Reason(_stored);
            if (_unread || (_refused && loadable))
            {
                reason = "menu.notLoaded";
            }
            var offered = reason != null || loadable;
            _home.EnableInClassList("offered", offered);
            ButtonLock.Set(_continue, reason == null);
            _continue.text = text.Get("menu.continue");
            _reason.text = reason == null ? "" : text.Get(reason);
            _reason.style.display = reason == null ? DisplayStyle.None : DisplayStyle.Flex;
            _play.text = text.Get(offered ? "menu.newGame" : "menu.play");
            // Beside a stored game it is not the way on.
            ButtonRole.Give(_play, offered ? ButtonRole.Plain : ButtonRole.Go);
        }

        private static string Reason(StoredGame stored)
        {
            return stored.State switch
            {
                StoredState.Newer => "yard.needsNewer",
                StoredState.Damaged => "yard.damaged",
                StoredState.Unfit => stored.Fault switch
                {
                    ShipFault.Newer => "yard.needsNewer",
                    ShipFault.UnknownPart => "yard.unknownPart",
                    _ => "yard.damaged"
                },
                _ => null
            };
        }

        private void Continue()
        {
            ButtonLock.Set(_menu, false);
            _continuing = true;
        }
    }
}
