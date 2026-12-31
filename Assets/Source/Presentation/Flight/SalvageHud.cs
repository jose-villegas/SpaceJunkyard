using Shared.Localization;
using Shared.Odometer;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    [RequireComponent(typeof(UIDocument))]
    internal sealed partial class SalvageHud : MonoBehaviour
    {
        // The class of the state in PanelHead.uss.
        internal const string OutOfEnergy = "kind-energy";
        [SerializeField] private UIDocument _resources;
        [SerializeField, Tooltip("Switched off while the yard covers the flight.")] private GameObject[] _view;
        [SerializeField] private Camera _camera;
        [SerializeField] private StationNames _stationNames;
        [SerializeField, Tooltip("The ring of the meeting point and the dots of Pe and Ap.")] private Material _marks;
        private TimeControls _time;
        private SalvageHudSystem _bridge;
        private VisualElement _selection;
        private Entity _shownShip;
        private IconToggle _ship;
        private ShipFrame _frame;
        private ShipRoom _room;
        private PanelBadge _state;
        private IconToggle _money;
        private IconToggle _orbit;
        private VisualElement _orbitPanel;
        private VisualElement _targetKey;
        private bool _mapped;
        private MapFrame _mapFrame;
        // The last ship in view, also while there is none.
        private Entity _mappedShip;
        private ShipMessages _messages;
        private FleetControls _fleet;
        private FlightSounds _sounds;
        private ClayTouch _touch;
        private ClayTouch _moneyTouch;
        private ShipCargo _shownCargo;
        private NumberDrum _cash;
        private long _balance;
        private OrbitMap _map;
        private FlightCamera _flight;
        private System.IDisposable _language;
        private ILocalizer _text;
        private string _message;
        private Entity _place;
        private (CollectionPhase Phase, bool Flying, bool Empty) _doing;

        internal FlightLook Look => _flight.Look;

        private void OnEnable()
        {
            _bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            _bridge.StationNames = _stationNames;
            var commands = GetComponent<UIDocument>().rootVisualElement;
            var resources = _resources.rootVisualElement;
            _selection = commands.Q("selection-panel");
            _shownShip = Entity.Null;
            _state = _selection.Q<PanelBadge>("ship-state");
            _ship = new IconToggle(_selection, "Ship", PanelSize.Open, true);
            _frame = new ShipFrame(_selection, _ship, _bridge);
            _messages = new ShipMessages(new MessageList(_selection.Q("message-panel")), _bridge, StateLine,
                Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<AutoSaveSystem>());
            _room = new ShipRoom(_selection, _ship, _frame, _messages.List);
            _money = new IconToggle(resources.Q("resources-panel"), "Money", PanelSize.Open);
            _orbitPanel = commands.Q("orbit-panel");
            _orbit = new IconToggle(_orbitPanel, "Map");
            _mapped = false;
            _targetKey = _orbitPanel.Q("target-key");
            _time = new TimeControls(commands, _bridge, resources);
            _cash = new NumberDrum(resources.Q<Label>("cash"));
            // Before what keeps clear of its refusal.
            _fleet = new FleetControls(commands, resources, _bridge, _orbit);
            SetUpRefusals(commands, resources);
            _message = null;
            _map = new OrbitMap(_orbitPanel);
            _mapFrame = new MapFrame(_orbitPanel, _orbit, _bridge);
            _map.Aside = _mapFrame.Aside;
            _mapFrame.Turned += TurnMap;
            _mappedShip = Entity.Null;
            commands.RegisterCallback<CustomStyleResolvedEvent>(Paint);
            Paint(commands.customStyle);
            _language = GameLanguage.Watch(Translate);
            // Gone with the frame.
            _frame.Commands.Chosen += Order;
            _frame.List.Previewed += ShowWay;
            _frame.List.Closed += Follow;
            _frame.List.Refused += ExplainPlace;
            _frame.Head.Centred += Centre;
            _ship.Resized += ShowBadge;
            _bridge.YardClosed += ReturnToFlight;
            _bridge.CashChanged += ShowCash;
            _bridge.SelectionChanged += ShowSelection;
            _bridge.FuelChanged += ShowFuel;
            _bridge.EnergyChanged += ShowEnergy;
            _bridge.OrbitChanged += ShowFlight;
            _bridge.FleetChanged += ShowHead;
            ShowCash(_bridge.Cash);
            ShowSelection();
            ShowFuel(_bridge.FuelPercent);
            _sounds = new FlightSounds(_bridge);
            _flight = new FlightCamera(commands, _camera, _bridge, _map, _marks, resources);
            _fleet.Covers += _flight.Cover;
            // After the view, whose hands keep a pinch from pressing buttons.
            _touch = new ClayTouch(commands, gameObject.scene);
            _touch.Locked += ExplainLocked;
            _moneyTouch = new ClayTouch(resources, gameObject.scene);
            GameSound.StartAmbience();
            EnterCheats();
        }

        private void OnDisable()
        {
            LeaveCheats();
            _language.Dispose();
            _fleet.Covers -= _flight.Cover;
            _flight.Dispose();
            _touch.Locked -= ExplainLocked;
            _touch.Dispose();
            _moneyTouch.Dispose();
            _sounds.Dispose();
            _ship.Resized -= ShowBadge;
            _bridge.YardClosed -= ReturnToFlight;
            _fleet.Dispose();
            _bridge.CashChanged -= ShowCash;
            _bridge.SelectionChanged -= ShowSelection;
            _bridge.FuelChanged -= ShowFuel;
            _bridge.EnergyChanged -= ShowEnergy;
            _bridge.OrbitChanged -= ShowFlight;
            _bridge.FleetChanged -= ShowHead;
            _bridge.ShowWay(OrderAction.None, Entity.Null);
            _mapFrame.Turned -= TurnMap;
            _map.Dispose();
            _mapFrame.Dispose();
            GetComponent<UIDocument>().rootVisualElement?.UnregisterCallback<CustomStyleResolvedEvent>(Paint);
            _cash.Dispose();
            _room.Dispose();
            _messages.Dispose();
            _frame.Dispose();
            _ship.Dispose();
            _money.Dispose();
            _orbit.Dispose();
            _time.Dispose();
            DisposeRefusals();
        }

        private void Translate(ILocalizer text)
        {
            _text = text;
            GameLanguage.ApplyFont(GetComponent<UIDocument>().rootVisualElement, text.Language);
            GameLanguage.ApplyFont(_resources.rootVisualElement, text.Language);
            _frame.Translate(text);
            _messages.Translate(text);
            _fleet.Translate(text);
            ShowHead();
            ShowEnergy();
            _orbit.Tooltip = text.Get("hud.map");
            _mapFrame.Translate(text);
            _time.Translate(text);
            _orbitPanel.Q<Label>("current").text = "- - -  " + text.Get("hud.current");
            _orbitPanel.Q<Label>("sun-key").text = text.Get("hud.sunlight");
            _orbitPanel.Q<Label>("shadow-key").text = text.Get("hud.shadow");
            _targetKey.Q<Label>("target").text = text.Get("hud.target");
            _map.Translate(text);
            _message = null;
        }

        private void ShowCash(long cash)
        {
            _cash.Show(ShipyardHud.Dollars(cash), cash.CompareTo(_balance));
            _balance = cash;
            _money.Value = Short(cash);
        }

        // For the closed icon, which has little room. Always rounded down, so it never promises too much, nor hides a part of a debt.
        internal static string Short(long cash)
        {
            return cash switch
            {
                <= -1000 => $"-{Short(RoundUp(-cash))}",
                < 0 => ShipyardHud.Dollars(cash),
                < 1000 => $"${cash}",
                < 10_000 => Tenths(cash / 100, "k"),
                < 1_000_000 => $"${cash / 1000}k",
                < 10_000_000 => Tenths(cash / 100_000, "M"),
                _ => $"${cash / 1_000_000}M"
            };
        }

        // To the next amount that the short form can say.
        private static long RoundUp(long debt)
        {
            var step = debt switch
            {
                < 10_000 => 100,
                < 1_000_000 => 1000,
                < 10_000_000 => 100_000,
                _ => 1_000_000
            };
            return (debt + step - 1) / step * step;
        }

        private static string Tenths(long tenths, string unit)
        {
            return tenths % 10 == 0 ? $"${tenths / 10}{unit}" : $"${tenths / 10}.{tenths % 10}{unit}";
        }

        private void ShowSelection()
        {
            var selected = _bridge.Selected != Entity.Null;
            var changed = _shownShip != _bridge.Selected;
            if (changed)
            {
                _shownShip = _bridge.Selected;
                // It was about the ship before.
                _frame.List.Close();
                _why.Clear();
                _frame.Readings.Meet();
                ShowFuel(_bridge.FuelPercent, false);
                ShowEnergy(false);
                ResetStatusBeat();
                _state.Meet();
                ShowOrbitOf(_shownShip);
            }
            ShowHead();
            // Both are about the ship. They come back as they were left.
            _selection.style.display = _orbitPanel.style.display = selected ? DisplayStyle.Flex : DisplayStyle.None;
            var cargo = _bridge.Cargo;
            if (selected && (changed || cargo.Count != _shownCargo.Count || cargo.Capacity != _shownCargo.Capacity))
            {
                _shownCargo = cargo;
                _frame.Readings.ShowCargo(cargo, !changed);
            }
            foreach (var action in new[] { OrderAction.Refuel, OrderAction.Refit, OrderAction.Collect, OrderAction.Sell })
            {
                _frame.Commands.Allow(action, _bridge.Can(action));
            }
            _messages.Refresh();
        }

        // Whoever chooses another ship wants to see where it is. The first one of a game finds the map as it was left.
        private void ShowOrbitOf(Entity ship)
        {
            if (ship == Entity.Null)
            {
                return;
            }
            if (_mappedShip != Entity.Null && _mappedShip != ship)
            {
                _mapFrame.ShowOrbit();
            }
            _mappedShip = ship;
        }

        private void TurnMap()
        {
            _map.Aside = _mapFrame.Aside;
            _fleet.TurnMap();
        }

        // A new picture comes with the fleet, which has the same.
        private void ShowHead()
        {
            Texture2D picture = null;
            foreach (var ship in _bridge.Fleet)
            {
                picture = ship.Ship == _bridge.Selected ? ship.Picture : picture;
            }
            var name = _bridge.SelectedName ?? "";
            _frame.Head.ShowName(name, picture, _text.Format("hud.center", "ship", name));
            _map.Ship = name;
        }

        private void Centre()
        {
            _flight.Restore();
        }

        // Only a refit begins at once, as its ship is there already. All else goes to a station first, which the player chooses.
        private void Order(OrderAction action)
        {
            if (action == OrderAction.Refit)
            {
                GameSound.Press(Refit);
            }
            else if (_bridge.Can(action))
            {
                _frame.OpenList(action);
            }
            else
            {
                ExplainOrder(_frame.Commands.Button(action), action);
            }
        }

        private void ShowWay(Entity station)
        {
            _bridge.ShowWay(_frame.List.Purpose, station);
        }

        // Whether an order can be carried out shows only after the next step.
        private void Follow(bool sent)
        {
            if (sent)
            {
                GameSound.Await();
                _sounds.AwaitAnswer();
            }
        }

        private void Refit()
        {
            if (_bridge.OpenYard())
            {
                // The bridge falls silent under the yard, so nothing would end a burn.
                _sounds.StopBurn();
                SetFlightEnabled(false);
                SceneManager.LoadSceneAsync(SceneNames.Shipyard, LoadSceneMode.Additive).completed += CoverFlight;
            }
            else
            {
                ExplainOrder(_frame.Commands.Button(OrderAction.Refit), OrderAction.Refit);
            }
        }

        private void CoverFlight(AsyncOperation loaded)
        {
            // The flight may have been left while the yard was loading.
            if (this != null)
            {
                SetFlightVisible(false);
            }
        }

        private void ReturnToFlight()
        {
            SetFlightVisible(true);
            SetFlightEnabled(true);
        }

        private void SetFlightEnabled(bool enabled)
        {
            if (!enabled)
            {
                _flight.LetGo();
                _why.Clear();
            }
            _messages.Covered = !enabled;
            ButtonLock.Set(GetComponent<UIDocument>().rootVisualElement, enabled);
            ButtonLock.Set(_resources.rootVisualElement, enabled);
            _map.RefreshReader();
        }

        private void SetFlightVisible(bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            GetComponent<UIDocument>().rootVisualElement.style.display = display;
            _resources.rootVisualElement.style.display = display;
            foreach (var item in _view)
            {
                item.SetActive(visible);
            }
        }

        private void Paint(CustomStyleResolvedEvent evt)
        {
            Paint(evt.customStyle);
        }

        private void Paint(ICustomStyle style)
        {
            if (OrbitColors.Read(style) is { } colors)
            {
                _bridge.Colors = colors;
                _map.Paint(colors);
            }
        }

        private void ShowFuel(int percent)
        {
            ShowFuel(percent, true);
        }

        private void ShowFuel(int percent, bool roll)
        {
            var low = RunningLow.Fuel(percent);
            _frame.Readings.ShowFuel(percent, low, roll);
            _frame.Commands.ShowLowFuel(low);
        }

        private void ShowEnergy()
        {
            ShowEnergy(true);
        }

        private void ShowEnergy(bool roll)
        {
            _frame.Readings.Energy.Panel.tooltip = _text.Get(_bridge.Sunlit ? "hud.sunlight" : "hud.shadow");
            _frame.Readings.ShowEnergy(_bridge.EnergyPercent, _bridge.Sunlit, _bridge.ShortOfEnergy, roll);
        }

        private void ShowFlight(Vector3 center, Orbiter orbit, OrbitTransfer flight)
        {
            var phase = _bridge.Phase;
            var empty = FleetShip.Empty(_bridge.EnergyPercent > 0, flight);
            _doing = (phase, flight.Remaining > 0, empty);
            var message = Activity(orbit.Radius != 0, empty, _bridge.LowBattery, flight.Remaining > 0, _bridge.Cargo.Full, phase);
            if (message != _message || _place != _bridge.Destination)
            {
                (_message, _place) = (message, _bridge.Destination);
                _frame.Head.ShowState(RoleText.Bare(_text.Get(message)), _bridge.StationName(_place), Trouble(message) == OutOfEnergy);
            }
            FollowStatusBeat();
            _messages.Follow(empty);
            ShowBadge();
            var open = _mapFrame.OrbitShown;
            _map.Destination = _bridge.StationName(_bridge.Trip.Anchor);
            if (open)
            {
                if (!_mapped)
                {
                    _map.Translate(_text);
                }
                _targetKey.style.display = _bridge.Trip.Approaching ? DisplayStyle.Flex : DisplayStyle.None;
                _map.Show(orbit, flight, _bridge.Trip, _bridge.Exposure, _bridge.Sunlit);
            }
            else
            {
                _map.Folded(_bridge.Trip, _mapped);
            }
            _mapped = open;
        }

        // Fuel is on the command or beside its reading, unless there is only the rocket.
        private void ShowBadge()
        {
            var thirsty = _ship.Size == PanelSize.Icon && RunningLow.Fuel(_bridge.FuelPercent);
            var (level, sign) = FleetShip.State(_doing.Phase, _bridge.ShortOfEnergy, thirsty, _doing.Flying, _doing.Empty);
            _state.Show(level, sign);
        }

        // The key of what it says, or null while it is out of sight.
        private string StateLine()
        {
            return _frame.StateShown ? _message : null;
        }

        // What stops the ship has the colour of its badge. All else is calm.
        internal static string Trouble(string activity)
        {
            return activity switch
            {
                "hud.noEnergy" or "hud.lowBattery" => OutOfEnergy,
                _ => null
            };
        }

        internal static string Activity(bool ship, bool empty, bool lowBattery, bool flying, bool full, CollectionPhase phase)
        {
            if (!ship)
            {
                return "hud.none";
            }
            if (empty)
            {
                return "hud.noEnergy";
            }
            if (lowBattery)
            {
                return "hud.lowBattery";
            }
            if (phase == CollectionPhase.FlyingToBuyer)
            {
                return "hud.buyer";
            }
            if (flying)
            {
                return phase == CollectionPhase.FlyingToDepot ? "hud.depot" : "hud.matching";
            }
            return phase switch
            {
                CollectionPhase.Searching => "hud.search",
                CollectionPhase.WaitingForDebris or CollectionPhase.PausedPickup or CollectionPhase.PausedRefill => "hud.wait",
                CollectionPhase.Collecting => "hud.collecting",
                CollectionPhase.FlyingToDepot => "hud.depot",
                CollectionPhase.Refueling => "hud.refueling",
                _ => full ? "hud.full" : "hud.idle"
            };
        }
    }
}
