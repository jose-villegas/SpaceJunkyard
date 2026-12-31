using System;
using System.Collections;
using System.Threading;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    // Continue, in front of a new game once the game has saved itself. What is stored is read and the ships are made while the
    // menu is shown. A button that still waits for that shows dots, and remembers a tap.
    internal sealed partial class Launcher
    {
        [SerializeField] private ShipCatalog _catalog;
        [SerializeField] private Material _shipClay;
        [SerializeField] private GameObject _shipWing;
        [SerializeField, Tooltip("Flight deck, tail and radio, which every ship has.")] private GameObject[] _shipFittings;

        private enum Way
        {
            None,
            Continue,
            NewGame
        }

        // Then a new game no longer waits for a store that does not answer, in seconds.
        private const double LongestSearch = 10;
        private const string NotLoaded = "menu.notLoaded";

        private Button _continue;
        private Label _reason;
        private WaitingDots _continueWaits;
        private WaitingDots _playWaits;
        // Null until the store has answered.
        private StoredGame _stored;
        private FleetClay _fleet;
        // What was tapped last, until it can go on.
        private Way _wanted;
        private bool _leaving;
        private CancellationTokenSource _search;
        // Until it is known what is stored and whether the player has it in a save.
        private bool _searching;
        private double _since;
        private bool _late;
        private bool _mayHold;
        // The store answered, but nobody knows what is stored.
        private bool _unread;
        // It came back from the flight, which could not take it.
        private bool _refused;

        // In real time. A test need not wait for it.
        internal Func<double> Clock { private get; set; } = () => Time.realtimeSinceStartupAsDouble;

        private bool ContinueReady => _fleet is { Ready: true };
        // Without a file there is nothing to ask about.
        private bool NewGameReady => PartLibrary.Loaded && (!_searching || _late || (_stored == null && !_mayHold));

        private static GameLoadSystem Loading =>
            Unity.Entities.World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<GameLoadSystem>();

        private void Update()
        {
            if (_leaving)
            {
                return;
            }
            if (_searching && !_late && Clock() - _since > LongestSearch)
            {
                _late = true;
                ShowGame();
            }
            if (_fleet is { Ready: false } && PartLibrary.Loaded)
            {
                _fleet.Update();
                if (_fleet.Ready)
                {
                    ShowGame();
                }
            }
            GoOn();
        }

        private void EnterGame()
        {
            GameStore.Catalog = _catalog;
            _continue = _home.Q<Button>("continue");
            _reason = _home.Q<Label>("continue-reason");
            _continueWaits = _continue.Q<WaitingDots>("continue-loading");
            _playWaits = _play.Q<WaitingDots>("play-loading");
            _continue.clicked += Continue;
            _refused = _leaving = false;
            _wanted = Way.None;
            _mayHold = GameStore.MayHoldGame;
            FindGame();
            StartCoroutine(LoadRest());
        }

        // One after another, once the first picture is out.
        private IEnumerator LoadRest()
        {
            if (!PartLibrary.Loaded)
            {
                yield return null;
                yield return GameOpening.LoadParts();
                ShowGame();
            }
            GameOpening.LoadSound();
            GameSound.StartAmbience();
        }

        private void LeaveGame()
        {
            _continue.clicked -= Continue;
            _search.Cancel();
            _wanted = Way.None;
            _fleet?.Dispose();
            _fleet = null;
        }

        private async void FindGame()
        {
            _search?.Cancel();
            _search = new CancellationTokenSource();
            var ct = _search.Token;
            _stored = null;
            _unsaved = _unread = _late = false;
            _searching = true;
            _since = Clock();
            ShowGame();
            try
            {
                var stored = await GameStore.Auto.LoadAsync(_catalog, true, ct);
                _refused = stored.Revision != null && stored.Revision == Loading?.Refused;
                if (_refused)
                {
                    GameStore.Auto.Refuse();
                }
                if (stored.Detail != null)
                {
                    Debug.LogWarning($"The automatic save is {stored.State}: {stored.Detail}", this);
                }
                _stored = stored;
                _unread = stored.State == StoredState.Unknown;
                _fleet?.Dispose();
                _fleet = stored.Loadable && !_refused ? new FleetClay(stored.Save, Photograph, _catalog) { Revision = stored.Revision } : null;
                // Until the player's own saves are read, it counts as in none of them.
                _unsaved = _fleet != null;
                ShowGame();
                if (_unsaved)
                {
                    var holds = await GameStore.Own.HoldsAsync(stored.Save, _catalog, ct);
                    ct.ThrowIfCancellationRequested();
                    _unsaved = !holds;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // The menu went on without it.
                return;
            }
            catch (Exception problem)
            {
                Debug.LogException(problem, this);
                _unread = _stored == null;
            }
            _searching = _late = false;
            ShowGame();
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
                reason = NotLoaded;
            }
            var coming = _stored == null && !_unread && _mayHold;
            var offered = reason != null || loadable || coming;
            if (GameOpening.PartsFailed)
            {
                reason = NotLoaded;
            }
            if (GameOpening.PartsFailed || (_wanted == Way.Continue && (reason != null || !offered)))
            {
                _wanted = Way.None;
            }
            _home.EnableInClassList("offered", offered);
            ButtonLock.Set(_continue, reason == null);
            _continue.text = text.Get("menu.continue");
            _continueWaits.Waiting = offered && reason == null && !ContinueReady;
            ButtonRole.Give(_continue, _continueWaits.Waiting ? ButtonRole.Plain : ButtonRole.Go);
            _reason.text = reason == null ? "" : text.Get(reason);
            _reason.style.display = reason == null ? DisplayStyle.None : DisplayStyle.Flex;
            _play.text = text.Get(offered ? "menu.newGame" : "menu.play");
            ButtonLock.Set(_play, !GameOpening.PartsFailed);
            _playWaits.Waiting = !NewGameReady && !GameOpening.PartsFailed;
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
            _wanted = Way.Continue;
            GoOn();
        }

        // The menu stays open while a tap waits, so that nothing slow keeps the player from the settings.
        private void GoOn()
        {
            if (_wanted == Way.Continue && ContinueReady)
            {
                Leave();
                Loading.Await(_fleet, _catalog);
                _fleet = null;
                SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            }
            else if (_wanted == Way.NewGame && NewGameReady)
            {
                _wanted = Way.None;
                StartNewGame();
            }
        }

        private void Leave()
        {
            _wanted = Way.None;
            _leaving = true;
            _search.Cancel();
            ButtonLock.Set(_menu, false);
        }
    }
}
