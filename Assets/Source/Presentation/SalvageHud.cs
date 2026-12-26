using Shared.Localization;
using Shared.Odometer;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    [RequireComponent(typeof(UIDocument))]
    internal sealed partial class SalvageHud : MonoBehaviour
    {
        // The classes of the state line in Salvage.uss.
        internal const string OutOfEnergy = "kind-energy";
        internal const string Stuck = "stuck";
        [SerializeField] private UIDocument _resources;
        [SerializeField, Tooltip("Switched off while the yard covers the flight.")] private GameObject[] _view;
        [SerializeField] private Camera _camera;
        private TimeControls _time;
        private SalvageHudSystem _bridge;
        private VisualElement _selection;
        private Entity _shownShip;
        private Label _name;
        private IconToggle _ship;
        private ShipRoom _room;
        private PanelBadge _state;
        private IconToggle _money;
        private IconToggle _orbit;
        private VisualElement _orbitPanel;
        private VisualElement _targetKey;
        private bool _mapped;
        private int _arrival;
        private Button _collect;
        private Button _sell;
        private Button _refit;
        private ShipMessages _messages;
        private FleetControls _fleet;
        private FlightSounds _sounds;
        private ClayTouch _touch;
        private ClayTouch _moneyTouch;
        private VisualElement _cargoFill;
        private NumberDrum _cargo;
        private ShipCargo _shownCargo;
        private IconDrum _exposure;
        private NumberDrum _cash;
        private long _balance;
        private Label _status;
        private VisualElement _fuel;
        private VisualElement _fill;
        private NumberDrum _percent;
        private int _fuelLevel;
        private VisualElement _energy;
        private VisualElement _energyFill;
        private NumberDrum _energyPercent;
        private int _charge;
        private bool _powered;
        private Pulse _lowFuel;
        private Pulse _lowEnergy;
        private OrbitMap _map;
        private FlightCamera _flight;
        private System.IDisposable _language;
        private ILocalizer _text;
        private string _message;

        private void OnEnable()
        {
            _bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            var commands = GetComponent<UIDocument>().rootVisualElement;
            var resources = _resources.rootVisualElement;
            _selection = commands.Q("selection-panel");
            _shownShip = Entity.Null;
            _name = _selection.Q<Label>("ship-name");
            _state = _selection.Q<PanelBadge>("ship-state");
            _ship = new IconToggle(_selection, "Ship", PanelSize.Open, true);
            _messages = new ShipMessages(new MessageList(_selection.Q("message-panel")), _bridge, StateLine,
                Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<AutoSaveSystem>());
            _room = new ShipRoom(_selection, _ship, _messages.List);
            _money = new IconToggle(resources.Q("resources-panel"), "Money", PanelSize.Open);
            _orbitPanel = commands.Q("orbit-panel");
            _orbit = new IconToggle(_orbitPanel, "Map");
            _mapped = false;
            _arrival = -1;
            _targetKey = _orbitPanel.Q("target-key");
            _collect = _selection.Q<Button>("collect");
            _sell = _selection.Q<Button>("sell");
            _refit = _selection.Q<Button>("refit");
            _cargoFill = _selection.Q("cargo-fill");
            _cargo = new NumberDrum(_selection.Q<Label>("cargo-count"));
            _time = new TimeControls(commands, _bridge, resources);
            _cash = new NumberDrum(resources.Q<Label>("cash"));
            _status = _selection.Q<Label>("status");
            _fuel = _selection.Q("fuel");
            _fill = _fuel.Q("fuel-fill");
            _percent = new NumberDrum(_fuel.Q<Label>("fuel-percent"));
            _energy = _selection.Q("energy");
            _energyFill = _energy.Q("energy-fill");
            _energyPercent = new NumberDrum(_energy.Q<Label>("energy-percent"));
            _exposure = new IconDrum(_energy.Q("exposure"), _energy.Q("eclipse"), _energy.Q("sun"));
            _lowFuel = new Pulse(_fuel).Add(_fuel.Q("tank"), 0.18f, 0.28f, _fuel.Q("tank")).Add(_fill, 0.16f, 0.26f, _fill, true);
            // The sun only grows: a lighter yellow would come close to white.
            _lowEnergy = new Pulse(_energy).Add(_energy.Q("exposure"), 0.18f, 0.28f, _energy.Q("eclipse"))
                .Add(_energyFill, 0.16f, 0.26f, _energyFill, true);
            _message = null;
            _map = new OrbitMap(_orbitPanel);
            commands.RegisterCallback<CustomStyleResolvedEvent>(Paint);
            Paint(commands.customStyle);
            _fleet = new FleetControls(commands, _bridge, _orbit);
            _language = GameLanguage.Watch(Translate);
            _collect.clicked += Collect;
            _sell.clicked += Sell;
            _refit.clicked += OpenYard;
            _bridge.YardClosed += ReturnToFlight;
            _bridge.CashChanged += ShowCash;
            _bridge.SelectionChanged += ShowSelection;
            _bridge.FuelChanged += ShowFuel;
            _bridge.EnergyChanged += ShowEnergy;
            _bridge.OrbitChanged += ShowFlight;
            ShowCash(_bridge.Cash);
            ShowSelection();
            ShowFuel(_bridge.FuelPercent);
            _sounds = new FlightSounds(_bridge);
            _flight = new FlightCamera(commands, _camera, _bridge, resources);
            // After the view, whose hands keep a pinch from pressing buttons.
            _touch = new ClayTouch(commands);
            _moneyTouch = new ClayTouch(resources);
            GameSound.StartAmbience();
            EnterCheats();
        }

        private void OnDisable()
        {
            LeaveCheats();
            _language.Dispose();
            _flight.Dispose();
            _touch.Dispose();
            _moneyTouch.Dispose();
            _sounds.Dispose();
            _collect.clicked -= Collect;
            _sell.clicked -= Sell;
            _refit.clicked -= OpenYard;
            _bridge.YardClosed -= ReturnToFlight;
            _fleet.Dispose();
            _bridge.CashChanged -= ShowCash;
            _bridge.SelectionChanged -= ShowSelection;
            _bridge.FuelChanged -= ShowFuel;
            _bridge.EnergyChanged -= ShowEnergy;
            _bridge.OrbitChanged -= ShowFlight;
            _map.Dispose();
            GetComponent<UIDocument>().rootVisualElement?.UnregisterCallback<CustomStyleResolvedEvent>(Paint);
            _cash.Dispose();
            _cargo.Dispose();
            _percent.Dispose();
            _energyPercent.Dispose();
            _exposure.Dispose();
            _room.Dispose();
            _messages.Dispose();
            _ship.Dispose();
            _money.Dispose();
            _orbit.Dispose();
            _time.Dispose();
        }

        private void Translate(ILocalizer text)
        {
            _text = text;
            GameLanguage.ApplyFont(GetComponent<UIDocument>().rootVisualElement, text.Language);
            GameLanguage.ApplyFont(_resources.rootVisualElement, text.Language);
            _collect.text = text.Get("hud.collect");
            _sell.text = text.Get("hud.sell");
            _refit.text = text.Get("hud.refit");
            _messages.Translate(text);
            _fleet.Translate(text);
            _selection.Q<Label>("cargo-label").text = text.Get("hud.cargo");
            _fuel.Q<Label>("fuel-label").text = text.Get("hud.fuel");
            _energy.Q<Label>("energy-label").text = text.Get("hud.energy");
            ShowEnergy();
            _orbit.Tooltip = text.Get("hud.orbit");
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
            _cash.Show($"${cash}", cash.CompareTo(_balance));
            _balance = cash;
            _money.Value = Short(cash);
        }

        // For the closed icon, which has room for five letters. Always rounded down, so it never promises too much.
        internal static string Short(long cash)
        {
            return cash switch
            {
                < 1000 => $"${cash}",
                < 10_000 => Tenths(cash / 100, "k"),
                < 1_000_000 => $"${cash / 1000}k",
                < 10_000_000 => Tenths(cash / 100_000, "M"),
                _ => $"${cash / 1_000_000}M"
            };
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
                _percent.Show($"{_bridge.FuelPercent}%", 0);
                _energyPercent.Show($"{_bridge.EnergyPercent}%", 0);
                _exposure.Show(_bridge.Sunlit, false);
                _lowFuel.Meet();
                _lowEnergy.Meet();
                _state.Meet();
            }
            _name.text = _bridge.SelectedName;
            // Both are about the ship. They come back as they were left.
            _selection.style.display = _orbitPanel.style.display = selected ? DisplayStyle.Flex : DisplayStyle.None;
            var cargo = _bridge.Cargo;
            if (selected && (changed || cargo.Count != _shownCargo.Count || cargo.Capacity != _shownCargo.Capacity))
            {
                _cargo.Show($"{cargo.Count}/{cargo.Capacity}", changed ? 0 : cargo.Count.CompareTo(_shownCargo.Count));
                _shownCargo = cargo;
                _cargoFill.style.width = Length.Percent(100f * cargo.Count / Mathf.Max(1, cargo.Capacity));
            }
            ShowActions();
        }

        private void ShowActions()
        {
            ButtonLock.Set(_collect, _bridge.CanCollect);
            ButtonLock.Set(_sell, _bridge.CanSell);
            // An empty ship in a berth has nothing to sell, so a refit takes that place.
            var refit = _bridge.AtYard && _bridge.Cargo.Count == 0;
            _sell.style.display = refit ? DisplayStyle.None : DisplayStyle.Flex;
            _refit.style.display = refit ? DisplayStyle.Flex : DisplayStyle.None;
            ButtonLock.Set(_refit, _bridge.CanRefit);
            _messages.Refresh();
        }

        private void Collect()
        {
            GameSound.Press(() => Expect(_bridge.RequestCollection()));
        }

        private void Sell()
        {
            GameSound.Press(() => Expect(_bridge.RequestSale()));
        }

        // Whether an order can be carried out shows only after the next step.
        private void Expect(bool ordered)
        {
            if (ordered)
            {
                GameSound.Await();
                _sounds.AwaitAnswer();
                _messages.AwaitAnswer();
            }
        }

        private void OpenYard()
        {
            if (_bridge.OpenYard())
            {
                // The bridge falls silent under the yard, so nothing would end a burn.
                _sounds.StopBurn();
                SetFlightEnabled(false);
                SceneManager.LoadSceneAsync("Shipyard", LoadSceneMode.Additive).completed += CoverFlight;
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
            }
            _messages.Covered = !enabled;
            ButtonLock.Set(GetComponent<UIDocument>().rootVisualElement, enabled);
            ButtonLock.Set(_resources.rootVisualElement, enabled);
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
            _percent.Show($"{percent}%", percent.CompareTo(_fuelLevel));
            _fuelLevel = percent;
            _fill.style.width = Length.Percent(percent);
            _lowFuel.Show(RunningLow.Fuel(percent));
        }

        private void ShowEnergy()
        {
            _energy.EnableInClassList("sunlit", _bridge.Sunlit);
            _energy.tooltip = _text.Get(_bridge.Sunlit ? "hud.sunlight" : "hud.shadow");
            _exposure.Show(_bridge.Sunlit);
            var charge = _bridge.EnergyPercent;
            _energyPercent.Show($"{charge}%", charge == 0 ? 0 : charge.CompareTo(_charge));
            _charge = charge;
            _energyFill.style.width = Length.Percent(charge);
            _lowEnergy.Show(_bridge.ShortOfEnergy);
            // Orders and messages depend on having power, not on how much.
            if (_powered != charge > 0)
            {
                _powered = charge > 0;
                ShowActions();
            }
        }

        private void ShowFlight(Vector3 center, Orbiter orbit, OrbitTransfer flight)
        {
            var phase = _bridge.Phase;
            var empty = FleetShip.Empty(_bridge.EnergyPercent > 0, flight);
            var (level, doing) = FleetShip.State(phase, _bridge.ShortOfEnergy, RunningLow.Fuel(_bridge.FuelPercent), flight.Remaining > 0, empty);
            var message = Activity(orbit.Radius != 0, level, empty, _bridge.LowBattery, flight.Remaining > 0, phase);
            if (message != _message)
            {
                _message = message;
                _status.text = RoleText.Bare(_text.Get(message));
                var trouble = Trouble(message);
                _status.EnableInClassList(OutOfEnergy, trouble == OutOfEnergy);
                _status.EnableInClassList(Stuck, trouble == Stuck);
            }
            _messages.Follow(empty);
            // It stays when the panel is closed.
            _state.Show(level, doing);
            var open = _orbit.Size == PanelSize.Open;
            if (open)
            {
                if (!_mapped)
                {
                    _map.Translate(_text);
                }
                _targetKey.style.display = flight.Remaining > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _map.Show(orbit, flight, _bridge.Destination, phase == CollectionPhase.Collecting,
                    _bridge.Exposure, _bridge.Sunlit);
            }
            else
            {
                ShowArrival(flight.Remaining);
            }
            _mapped = open;
        }

        // The key of what it says, or null while it is out of sight: only the open panel shows it.
        private string StateLine()
        {
            return _ship.Size == PanelSize.Open ? _message : null;
        }

        // Minutes and seconds on the closed map, only while the ship is on its way.
        private void ShowArrival(double remaining)
        {
            var seconds = (int)System.Math.Ceiling(remaining);
            if (seconds != _arrival)
            {
                _arrival = seconds;
                _orbit.Value = seconds > 0 ? $"{seconds / 60}:{seconds % 60:00}" : "";
            }
        }

        // What stops the ship has the colour of its badge. All else is calm.
        internal static string Trouble(string activity)
        {
            return activity switch
            {
                "hud.noEnergy" or "hud.lowBattery" => OutOfEnergy,
                "hud.noFuelRoute" or "hud.noBuyer" => Stuck,
                _ => null
            };
        }

        // The level is that of the badge, from FleetShip.State, so that both speak of the same trouble.
        internal static string Activity(bool ship, MessageLevel level, bool empty, bool lowBattery, bool flying, CollectionPhase phase)
        {
            if (!ship)
            {
                return "hud.none";
            }
            if (level == MessageLevel.Error)
            {
                return phase == CollectionPhase.NoBuyer ? "hud.noBuyer" : "hud.noFuelRoute";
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
                _ => "hud.idle"
            };
        }
    }
}
