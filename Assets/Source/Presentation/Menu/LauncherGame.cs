using System;
using System.Collections;
using System.Threading;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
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
        private CancellationTokenSource _screen;
        private Coroutine _rest;
        private bool _partsReady;
        private bool _partsFailed;
        private bool _shipsAllowed;
        private bool _shipsFailed;
        private bool _wayFailed;
        private LoadingSign.Job _opening;
        private BackdropReveal _backdrop;
        private ScreenToast _storageNotice;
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

        private bool ContinueReady => _partsReady && _shipsAllowed && _fleet is { Ready: true };
        // Without a file there is nothing to ask about.
        private bool NewGameReady => _partsReady && (!_searching || _late || !PossibleGame);
        private bool PossibleGame => _stored?.State switch
        {
            null or StoredState.Unknown => _mayHold,
            StoredState.None => false,
            _ => true
        };

        private static GameLoadSystem Loading =>
            Unity.Entities.World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<GameLoadSystem>();

        private void Update()
        {
            _backdrop.Step(Time.unscaledDeltaTime);
            DesignWrites.Deliver(_storageNotice);
            if (_leaving)
            {
                return;
            }
            if (_searching && !_late && Clock() - _since > LongestSearch)
            {
                _late = true;
                ShowGame();
            }
            if (_shipsAllowed && _fleet is { Ready: false } && _partsReady)
            {
                BuildShips();
            }
            GoOn();
            FinishOpening();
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
            _wayFailed = false;
            _partsReady = PartLibrary.Loaded && (!Debug.isDebugBuild || LoadingSteps.Chosen(LoadingStep.PartTables) == LoadingEffect.None);
            _partsFailed = false;
            _screen = new CancellationTokenSource();
            _opening = LoadingSign.StartLoading();
            _backdrop = new BackdropReveal(_menu.parent.Q("launcher-backdrop"), _camera.backgroundColor);
            _storageNotice = new ScreenToast(_menu, _home, _sheet, _popup);
            _wanted = Way.None;
            _mayHold = GameStore.MayHoldGame;
            FindGame();
            _rest = StartCoroutine(LoadRest());
            ShowBackdrop(_screen.Token);
        }

        // One after another, once the first picture is out.
        private IEnumerator LoadRest()
        {
            yield return null;
            GameOpening.LoadSound();
            GameSound.StartAmbience();
            if (!_partsReady)
            {
                yield return GameOpening.LoadParts(_screen.Token, ready => (_partsReady, _partsFailed) = (ready, !ready));
                ShowGame();
            }
        }

        private void LeaveGame()
        {
            _continue.clicked -= Continue;
            Cancel(ref _search);
            Cancel(ref _screen);
            StopCoroutine(_rest);
            _storageNotice.Dispose();
            _opening?.Dispose();
            _opening = null;
            _wanted = Way.None;
            _fleet?.Dispose();
            _fleet = null;
        }

        private async void FindGame()
        {
            Cancel(ref _search);
            _search = new CancellationTokenSource();
            var ct = _search.Token;
            _stored = null;
            _destination = OwnSaveResult.Failed;
            _ownSlot = 0;
            _fleet?.Dispose();
            _fleet = null;
            _shipsAllowed = _shipsFailed = false;
            _unsaved = _unread = _late = false;
            _searching = true;
            _since = Clock();
            ShowGame();
            try
            {
                var stored = await LoadingSteps.Read(LoadingStep.SaveFile,
                    () => GameStore.ReadForMenu(() => GameStore.Auto.LoadAsync(_catalog, true, ct), ct),
                    default(StoredGame), ct);
                if (stored == null)
                {
                    _unread = true;
                    return;
                }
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
                    AllowShips(ct);
                    var (holds, result, number) = await GameStore.ReadForMenu(
                        () => GameStore.Own.InspectAsync(stored.Save, _catalog, ct), ct);
                    ct.ThrowIfCancellationRequested();
                    _unsaved = !holds;
                    _destination = result;
                    _ownSlot = number;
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
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    _searching = _late = false;
                    ShowGame();
                }
            }
        }

        private static void Cancel(ref CancellationTokenSource source)
        {
            var current = source;
            source = null;
            current?.Cancel();
            current?.Dispose();
        }

        private async void AllowShips(CancellationToken token)
        {
            try
            {
                _shipsAllowed = await LoadingSteps.Before(LoadingStep.Ships, token);
                _shipsFailed = !_shipsAllowed;
                ShowGame();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The answer belongs to a different visit.
            }
        }

        private void BuildShips()
        {
            try
            {
                _fleet.Update();
            }
            catch (Exception problem)
            {
                Debug.LogException(problem, this);
                _shipsAllowed = false;
                _shipsFailed = true;
            }
            if (_shipsFailed || _fleet.Ready)
            {
                ShowGame();
            }
        }

        private async void ShowBackdrop(CancellationToken token)
        {
            var roots = Array.FindAll(gameObject.scene.GetRootGameObjects(),
                root => root != gameObject && root != _camera.gameObject && root.GetComponent<Light>() == null && root.activeSelf);
            var sky = _sky.gameObject;
            var wasOn = sky.activeSelf;
            sky.SetActive(false);
            foreach (var root in roots)
            {
                root.SetActive(false);
            }
            try
            {
                await Awaitable.NextFrameAsync(token);
                if (await LoadingSteps.Before(LoadingStep.Backdrop, token))
                {
                    _backdrop.Reveal();
                    RestoreBackdrop(roots, sky, wasOn);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                RestoreBackdrop(roots, sky, wasOn);
            }
        }

        private static void RestoreBackdrop(GameObject[] roots, GameObject sky, bool wasOn)
        {
            if (sky == null)
            {
                return;
            }
            sky.SetActive(wasOn);
            foreach (var root in roots)
            {
                if (root != null)
                {
                    root.SetActive(true);
                }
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
            if (PossibleGame && (_unread || (_refused && loadable) || _shipsFailed || _wayFailed))
            {
                reason = NotLoaded;
            }
            var coming = _stored == null && !_unread && _mayHold;
            var offered = PossibleGame && (reason != null || loadable || coming);
            if (_partsFailed)
            {
                reason = NotLoaded;
            }
            if (_partsFailed || (_wanted == Way.Continue && (reason != null || !offered)))
            {
                _wanted = Way.None;
            }
            _home.EnableInClassList("offered", offered);
            ButtonLock.Set(_continue, reason == null);
            _continue.text = text.Get("menu.continue");
            var waiting = offered && reason == null && !ContinueReady;
            if (_continueWaits.Waiting && !waiting && ContinueReady)
            {
                ButtonLock.Soften(_continue);
            }
            _continueWaits.Waiting = waiting;
            _continue.EnableInClassList("has-wait", waiting);
            ButtonRole.Give(_continue, _continueWaits.Waiting ? ButtonRole.Plain : ButtonRole.Go);
            _reason.text = reason == null ? "" : text.Get(reason);
            _reason.style.display = reason == null || !offered ? DisplayStyle.None : DisplayStyle.Flex;
            _play.text = text.Get(offered ? "menu.newGame" : "menu.play");
            ButtonLock.Set(_play, !_partsFailed);
            var playReason = _home.Q<Label>("play-reason");
            var playRefused = _partsFailed || _wayFailed && !offered;
            playReason.text = playRefused ? text.Get(NotLoaded) : "";
            playReason.style.display = playRefused ? DisplayStyle.Flex : DisplayStyle.None;
            _playWaits.Waiting = !NewGameReady && !_partsFailed;
            _play.EnableInClassList("has-wait", _playWaits.Waiting);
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
                EnterScene(SceneNames.SampleScene, () =>
                {
                    Loading.Await(_fleet, _catalog);
                    _fleet = null;
                });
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
            ButtonLock.Set(_menu, false);
        }

        private void FinishOpening()
        {
            if (_opening == null || !_partsFailed && (!_partsReady || _searching && PossibleGame ||
                _fleet != null && !ContinueReady && !_shipsFailed))
            {
                return;
            }
            _opening.End(!_partsFailed && (!PossibleGame || !_unread && !_shipsFailed && !_refused));
            _opening = null;
        }

        private async void EnterScene(string scene, Action enter)
        {
            if (_leaving)
            {
                return;
            }
            using var way = LoadingSign.StartLoading();
            _opening?.End(true);
            _opening = null;
            Leave();
            var token = _screen.Token;
            try
            {
                if (!await LoadingSteps.Before(LoadingStep.WayIn, token))
                {
                    _wayFailed = true;
                    _leaving = false;
                    _question.Close();
                    ButtonLock.Set(_menu, true);
                    ShowGame();
                    return;
                }
                Cancel(ref _search);
                var flight = scene == SceneNames.SampleScene ? Loading : null;
                enter();
                await SceneManager.LoadSceneAsync(scene);
                var exit = Application.exitCancellationToken;
                await Awaitable.NextFrameAsync(exit);
                while (flight is { Awaiting: true, Refused: null })
                {
                    await Awaitable.NextFrameAsync(exit);
                }
                way.End(flight?.Refused == null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || Application.exitCancellationToken.IsCancellationRequested)
            {
                // The launcher has gone.
            }
        }
    }
}
