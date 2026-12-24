using Shared.Localization;
using Shared.Odometer;
using Shared.Sound;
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
    internal sealed class SalvageHud : MonoBehaviour
    {
        private static readonly int[] Rates = { 1, 10, 30, 120 };
        [SerializeField] private UIDocument _resources;
        [SerializeField, Tooltip("Switched off while the yard covers the flight.")] private GameObject[] _view;
        [SerializeField] private Camera _camera;
        [SerializeField, Tooltip("Hangs behind the ship at every zoom.")] private Transform _backdrop;
        private readonly Button[] _speeds = new Button[Rates.Length];
        private readonly System.Action[] _requests = new System.Action[Rates.Length];
        private SalvageHudSystem _bridge;
        private VisualElement _selection;
        private Entity _shownShip;
        private Label _name;
        private Button _orbitToggle;
        private VisualElement _orbitPanel;
        private VisualElement _targetKey;
        private bool _orbitVisible;
        private Button _collect;
        private Button _sell;
        private Button _refit;
        private SalvageGuide _guide;
        private FleetControls _fleet;
        private FlightSounds _sounds;
        private ButtonTaps _taps;
        private VisualElement _cargoFill;
        private NumberDrum _cargo;
        private ShipCargo _shownCargo;
        private IconDrum _orbitIcon;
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
        private bool _low;
        private OrbitMap _map;
        private FlightZoom _zoom;
        private System.IDisposable _language;
        private ILocalizer _text;
        private string _message;

        private void OnEnable()
        {
            _bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            var commands = GetComponent<UIDocument>().rootVisualElement;
            _selection = commands.Q("selection-panel");
            _shownShip = Entity.Null;
            _name = _selection.Q<Label>("ship-name");
            _orbitToggle = _selection.Q<Button>("orbit-toggle");
            _orbitIcon = new IconDrum(_orbitToggle, _orbitToggle.Q("orbit-icon"), _orbitToggle.Q("orbit-active"));
            _orbitPanel = commands.Q("orbit-panel");
            _targetKey = _orbitPanel.Q("target-key");
            _orbitToggle.clicked += ToggleOrbit;
            SetOrbitVisible(false);
            _collect = _selection.Q<Button>("collect");
            _sell = _selection.Q<Button>("sell");
            _refit = _selection.Q<Button>("refit");
            _cargoFill = _selection.Q("cargo-fill");
            _cargo = new NumberDrum(_selection.Q<Label>("cargo-count"));
            var simulation = commands.Q("simulation-panel");
            for (var i = 0; i < Rates.Length; i++)
            {
                var rate = Rates[i];
                _speeds[i] = simulation.Q<Button>($"speed-{rate}");
                _requests[i] = () => _bridge.RequestSpeed(rate);
                _speeds[i].clicked += _requests[i];
            }
            _cash = new NumberDrum(_resources.rootVisualElement.Q<Label>("cash"));
            _status = _selection.Q<Label>("status");
            _fuel = _selection.Q("fuel");
            _fill = _fuel.Q("fuel-fill");
            _percent = new NumberDrum(_fuel.Q<Label>("fuel-percent"));
            _energy = _selection.Q("energy");
            _energyFill = _energy.Q("energy-fill");
            _energyPercent = new NumberDrum(_energy.Q<Label>("energy-percent"));
            _exposure = new IconDrum(_energy.Q("exposure"), _energy.Q("eclipse"), _energy.Q("sun"));
            _message = null;
            _map = new OrbitMap(_orbitPanel);
            _guide = new SalvageGuide(_selection.Q("tip"), _bridge);
            _fleet = new FleetControls(commands, _bridge, _guide);
            _language = GameLanguage.Watch(Translate);
            _collect.clicked += Collect;
            _sell.clicked += Sell;
            _refit.clicked += OpenYard;
            _bridge.YardClosed += ReturnToFlight;
            _bridge.CashChanged += ShowCash;
            _bridge.SelectionChanged += ShowSelection;
            _bridge.FuelChanged += ShowFuel;
            _bridge.EnergyChanged += ShowEnergy;
            _bridge.SpeedChanged += ShowSpeed;
            _bridge.OrbitChanged += ShowFlight;
            ShowSpeed(_bridge.Speed);
            ShowCash(_bridge.Cash);
            ShowSelection();
            ShowFuel(_bridge.FuelPercent);
            _sounds = new FlightSounds(_bridge);
            _taps = new ButtonTaps(commands, GameSound.Tap);
            _zoom = new FlightZoom(commands, _camera, _backdrop, _bridge);
            GameSound.StartAmbience();
        }

        private void OnDisable()
        {
            _language.Dispose();
            _zoom.Dispose();
            _taps.Dispose();
            _sounds.Dispose();
            _orbitToggle.clicked -= ToggleOrbit;
            _collect.clicked -= Collect;
            _sell.clicked -= Sell;
            _refit.clicked -= OpenYard;
            _bridge.YardClosed -= ReturnToFlight;
            _guide.Dispose();
            _fleet.Dispose();
            _bridge.CashChanged -= ShowCash;
            _bridge.SelectionChanged -= ShowSelection;
            _bridge.FuelChanged -= ShowFuel;
            _bridge.EnergyChanged -= ShowEnergy;
            _bridge.SpeedChanged -= ShowSpeed;
            _bridge.OrbitChanged -= ShowFlight;
            _map.Dispose();
            _cash.Dispose();
            _cargo.Dispose();
            _percent.Dispose();
            _energyPercent.Dispose();
            _exposure.Dispose();
            _orbitIcon.Dispose();
            for (var i = 0; i < Rates.Length; i++)
            {
                _speeds[i].clicked -= _requests[i];
            }
        }

        private void Translate(ILocalizer text)
        {
            _text = text;
            GameLanguage.ApplyFont(GetComponent<UIDocument>().rootVisualElement, text.Language);
            GameLanguage.ApplyFont(_resources.rootVisualElement, text.Language);
            _collect.text = text.Get("hud.collect");
            _sell.text = text.Get("hud.sell");
            _refit.text = text.Get("hud.refit");
            _guide.Translate(text);
            _fleet.Translate(text);
            _selection.Q<Label>("cargo-label").text = text.Get("hud.cargo");
            _fuel.Q<Label>("fuel-label").text = text.Get("hud.fuel");
            _energy.Q<Label>("energy-label").text = text.Get("hud.energy");
            ShowEnergy();
            _orbitToggle.tooltip = text.Get("hud.orbit");
            _orbitPanel.Q<Label>("current").text = "- - -  " + text.Get("hud.current");
            _orbitPanel.Q<Label>("sun-key").text = text.Get("hud.sunlight");
            _orbitPanel.Q<Label>("shadow-key").text = text.Get("hud.shadow");
            _targetKey.Q<Label>("target").text = text.Get("hud.target");
            _map.Translate(text);
            _message = null;
        }

        private void ShowSpeed(int rate)
        {
            var mint = (Color)new Color32(137, 235, 222, 255);
            for (var i = 0; i < Rates.Length; i++)
            {
                var active = Rates[i] == rate;
                _speeds[i].style.backgroundColor = active ? mint : Color.clear;
                _speeds[i].style.color = active ? (Color)new Color32(17, 22, 52, 255) : mint;
            }
        }

        private void ShowCash(long cash)
        {
            _cash.Show($"${cash}", cash.CompareTo(_balance));
            _balance = cash;
        }

        private void ShowSelection()
        {
            var selected = _bridge.Selected != Entity.Null;
            var changed = _shownShip != _bridge.Selected;
            if (!selected)
            {
                SetOrbitVisible(false, false);
            }
            if (changed)
            {
                _shownShip = _bridge.Selected;
                _percent.Show($"{_bridge.FuelPercent}%", 0);
                _energyPercent.Show($"{_bridge.EnergyPercent}%", 0);
                _exposure.Show(_bridge.Sunlit, false);
            }
            _name.text = _bridge.SelectedName;
            _selection.style.display = selected ? DisplayStyle.Flex : DisplayStyle.None;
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
            _collect.SetEnabled(_bridge.CanCollect);
            _sell.SetEnabled(_bridge.CanSell);
            // An empty ship in a berth has nothing to sell, so a refit takes that place.
            var refit = _bridge.AtYard && _bridge.Cargo.Count == 0;
            _sell.style.display = refit ? DisplayStyle.None : DisplayStyle.Flex;
            _refit.style.display = refit ? DisplayStyle.Flex : DisplayStyle.None;
            _refit.SetEnabled(_bridge.CanRefit);
            _guide.Refresh();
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
            GetComponent<UIDocument>().rootVisualElement.SetEnabled(enabled);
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

        private void ToggleOrbit()
        {
            SetOrbitVisible(!_orbitVisible && _shownShip != Entity.Null);
        }

        private void SetOrbitVisible(bool visible, bool animate = true)
        {
            _orbitVisible = visible;
            _orbitIcon.Show(visible, animate);
            if (visible)
            {
                _map.Translate(_text);
            }
            _orbitToggle.EnableInClassList("active", visible);
            _orbitPanel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ShowFuel(int percent)
        {
            _percent.Show($"{percent}%", percent.CompareTo(_fuelLevel));
            _fuelLevel = percent;
            _fill.style.width = Length.Percent(percent);
            _fill.style.backgroundColor = percent <= 20
                ? (Color)new Color32(255, 169, 80, 255)
                : (Color)new Color32(137, 235, 222, 255);
        }

        private void ShowEnergy()
        {
            _energy.EnableInClassList("sunlit", _bridge.Sunlit);
            _energy.EnableInClassList("kept", _bridge.OnlyKept);
            _energy.tooltip = _text.Get(_bridge.Sunlit ? "hud.sunlight" : "hud.shadow");
            _exposure.Show(_bridge.Sunlit);
            var charge = _bridge.EnergyPercent;
            _energyPercent.Show($"{charge}%", charge == 0 ? 0 : charge.CompareTo(_charge));
            _charge = charge;
            _energyFill.style.width = Length.Percent(charge);
            // Orders and tips depend on having power or enough of it to leave, not on how much.
            if (_powered != charge > 0 || _low != _bridge.LowBattery)
            {
                _low = _bridge.LowBattery;
                _powered = charge > 0;
                ShowActions();
            }
        }

        private void ShowFlight(Vector3 center, Orbiter orbit, OrbitTransfer flight)
        {
            var phase = _bridge.Phase;
            var message = Activity(orbit, flight, phase);
            if (message != _message)
            {
                _message = message;
                _status.text = _text.Get(message);
            }
            if (_orbitVisible)
            {
                _targetKey.style.display = flight.Remaining > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _map.Show(orbit, flight, _bridge.Destination, phase == CollectionPhase.Collecting,
                    _bridge.Exposure, _bridge.Sunlit);
            }
        }

        private string Activity(Orbiter orbit, OrbitTransfer flight, CollectionPhase phase)
        {
            if (orbit.Radius == 0)
            {
                return "hud.none";
            }
            if (_bridge.EnergyPercent == 0 && (flight.Remaining <= 0 || flight.Coasting))
            {
                return "hud.noEnergy";
            }
            if (_bridge.LowBattery || _bridge.OnlyKept)
            {
                return _bridge.OnlyKept ? "hud.kept" : "hud.lowBattery";
            }
            if (phase == CollectionPhase.FlyingToBuyer)
            {
                return "hud.buyer";
            }
            if (flight.Remaining > 0)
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
                CollectionPhase.NoFuelRoute => "hud.noFuelRoute",
                CollectionPhase.NoBuyer => "hud.noBuyer",
                _ => "hud.idle"
            };
        }
    }
}
