using Shared.Localization;
using Shared.Odometer;
using Shared.Sound;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Transforms;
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
            if (changed)
            {
                _shownShip = _bridge.Selected;
                SetOrbitVisible(false, false);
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
            _energy.tooltip = _text.Get(_bridge.Sunlit ? "hud.sunlight" : "hud.shadow");
            _exposure.Show(_bridge.Sunlit);
            var charge = _bridge.EnergyPercent;
            _energyPercent.Show($"{charge}%", charge == 0 ? 0 : charge.CompareTo(_charge));
            _charge = charge;
            _energyFill.style.width = Length.Percent(charge);
            // Orders and tips depend on having power, not on how much.
            if (_powered != charge > 0)
            {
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

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class SalvageHudSystem : SystemBase
    {
        internal event System.Action<long> CashChanged;
        internal event System.Action SelectionChanged;
        internal event System.Action YardClosed;
        internal event System.Action<int> FuelChanged;
        internal event System.Action EnergyChanged;
        internal event System.Action<int> SpeedChanged;
        internal event System.Action<Vector3, Orbiter, OrbitTransfer> OrbitChanged;
        // Every frame of the flight, once everything here is up to date.
        internal event System.Action Updated;
        internal event System.Action<float> ViewScaled;
        private ShipName _name;
        private bool _designed;
        private bool _yardOpen;
        private float _viewScale = 1;

        internal OrbitExposure Exposure { get; } = new();
        internal int Speed { get; private set; } = 1;
        internal long Cash { get; private set; }
        internal int FuelPercent { get; private set; }
        internal int EnergyPercent { get; private set; }
        internal bool Sunlit { get; private set; }
        // The clock moves and the ship has power. Without either its engines are silent.
        internal bool Running { get; private set; }
        // The engines show a flame. A fast-forwarded burn shows one for longer than it lasts.
        internal bool Burning { get; private set; }
        // The change of speed that the last step began, even if the burn was over within it.
        internal double Ignition { get; private set; }
        internal ShipCargo Cargo { get; private set; }
        private bool Ready => Selected != Entity.Null && Phase == CollectionPhase.Idle && EnergyPercent > 0;
        internal bool CanCollect => Ready && !Cargo.Full;
        internal bool CanSell => Ready && Cargo.Count > 0;
        internal bool CanRefit => Ready && AtYard;
        // Waiting in a habitat's berth with a design it can change.
        internal bool AtYard => Berthed && _designed;
        internal bool Berthed { get; private set; }
        internal CargoSale Sale { get; private set; }
        internal PreviousFit Before { get; private set; }
        internal int FlightsPerRefuel { get; private set; }
        // True from a refit that changed something until the sale that shows what it was worth.
        internal bool Refitted => Before.CargoCapacity > 0 && Before.Sale == Sale.Number &&
            (Before.CargoCapacity != Cargo.Capacity || Before.FlightsPerRefuel != FlightsPerRefuel);
        internal Orbiter Destination { get; private set; }
        // How far the selected ship's parts reach from its centre, or 0 before they are measured.
        internal float ShipRadius { get; private set; }
        // How far from the selected ship the farthest view must see, in world units. See FlightView.Reach.
        internal float Reach { get; private set; }
        // How much further the flight camera is than in the usual view. Guides keep their size on screen with it, from
        // the moment the camera moves.
        internal float ViewScale
        {
            get => _viewScale;
            set
            {
                if (_viewScale != value)
                {
                    _viewScale = value;
                    ViewScaled?.Invoke(value);
                }
            }
        }
        internal CollectionPhase Phase { get; private set; }
        internal Entity Selected { get; private set; }
        internal string SelectedName { get; private set; }

        protected override void OnUpdate()
        {
            UpdateGlobals();
            if (_yardOpen)
            {
                // Nothing moves and the yard covers it all. The first frame after it closes catches up.
                return;
            }
            SystemAPI.TryGetSingleton<ShipSelection>(out var selection);
            var entity = selection.Resolve(EntityManager);
            if (entity == Entity.Null)
            {
                if (Selected != Entity.Null)
                {
                    Selected = Entity.Null;
                    SelectedName = null;
                    _name = default;
                    Cargo = default;
                    ReadBusiness(entity, default);
                    Destination = default;
                    Phase = default;
                    ShipRadius = 0;
                    Reach = 0;
                    SelectionChanged?.Invoke();
                    OrbitChanged?.Invoke(default, default, default);
                }
                Running = Burning = false;
                Ignition = 0;
                UpdateFleet(entity);
                Updated?.Invoke();
                return;
            }
            UpdateSelection(entity);
            UpdateBurn(entity);
            ShipRadius = SystemAPI.TryGetSingleton<ShipExtent>(out var extent) && extent.Ship == entity ? extent.Radius : 0;
            UpdateReach(entity);
            UpdateFleet(entity);
            Updated?.Invoke();
        }

        internal void RequestSpeed(int rate)
        {
            SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = rate;
        }

        internal bool RequestCollection()
        {
            return Request(false);
        }

        internal bool RequestSale()
        {
            return Request(true);
        }

        // The simulation has not looked at this ship's order yet.
        internal bool HasOrder(Entity ship)
        {
            return EntityManager.HasComponent<CollectRequest>(ship) &&
                EntityManager.GetComponentData<CollectRequest>(ship).Pending;
        }

        internal bool OpenYard()
        {
            return CanRefit && RefitBay.TryOpen(EntityManager, Selected);
        }

        private bool Request(bool sell)
        {
            if ((sell ? CanSell : CanCollect) && SystemAPI.TryGetSingleton<ShipSelection>(out var selection) &&
                selection.Resolve(EntityManager) == Selected && SystemAPI.HasComponent<CollectRequest>(Selected) &&
                SystemAPI.GetComponent<ShipEnergy>(Selected).Powered)
            {
                var request = SystemAPI.GetComponentRW<CollectRequest>(Selected);
                if (!request.ValueRO.Pending)
                {
                    request.ValueRW = new CollectRequest { Pending = true, Sell = sell };
                    return true;
                }
            }
            return false;
        }

        private void UpdateGlobals()
        {
            var cash = SystemAPI.GetSingleton<GameResources>().Cash;
            if (Cash != cash)
            {
                Cash = cash;
                CashChanged?.Invoke(cash);
            }
            var speed = SystemAPI.GetSingleton<GameDynamics>().Speed;
            if (Speed != speed)
            {
                Speed = speed;
                SpeedChanged?.Invoke(speed);
            }
            var open = SystemAPI.HasSingleton<RefitBay>();
            if (_yardOpen && !open)
            {
                YardClosed?.Invoke();
            }
            _yardOpen = open;
        }

        private void UpdateSelection(Entity entity)
        {
            var source = default(Orbitable);
            var available = SystemAPI.TryGetSingletonEntity<Sunlight>(out var sun) &&
                SystemAPI.TryGetComponent(sun, out source) && source.Available;
            var range = available ? SystemAPI.GetComponent<Sunlight>(sun).Range : 0;
            UpdateMeters(entity, range > 0);
            var ship = SystemAPI.GetComponent<Collector>(entity);
            var cargo = SystemAPI.GetComponent<ShipCargo>(entity);
            SystemAPI.TryGetComponent<ShipName>(entity, out var name);
            if (entity != Selected || ship.Phase != Phase || cargo.Count != Cargo.Count ||
                cargo.Capacity != Cargo.Capacity || ReadBusiness(entity, ship) || name.Value != _name.Value)
            {
                _name = name;
                SelectedName = name.Value.ToString();
                ReadBusiness(entity, ship);
                Selected = entity;
                Cargo = cargo;
                Phase = ship.Phase;
                SelectionChanged?.Invoke();
            }
            if (OrbitChanged != null)
            {
                var orbit = SystemAPI.GetComponent<Orbiter>(entity);
                Destination = ReadDestination(ship, entity);
                var position = SystemAPI.GetComponent<LocalToWorld>(entity).Position;
                var center = position - orbit.CalculateCurrentEllipticalPosition(default);
                var flight = SystemAPI.GetComponent<OrbitTransfer>(entity);
                Exposure.Begin(flight.Remaining > 0 ? flight.Shape : new OrbitShape(orbit.Radius),
                    source.Center - center, range);
                UpdateExposure(center, range);
                OrbitChanged(center, orbit, flight);
            }
        }

        private void UpdateReach(Entity entity)
        {
            var orbit = SystemAPI.GetComponent<Orbiter>(entity);
            var flight = SystemAPI.GetComponent<OrbitTransfer>(entity);
            var moving = flight.Remaining > 0;
            SystemAPI.TryGetComponent<OrbiterPoint>(entity, out var home);
            var ring = 0.0;
            foreach (var (pocket, pocketEntity) in SystemAPI.Query<RefRO<Orbiter>>().WithAll<GarbageSpawnControl>()
                .WithEntityAccess())
            {
                if (!SystemAPI.TryGetComponent<OrbiterPoint>(pocketEntity, out var point) || point.Body == home.Body)
                {
                    ring = System.Math.Max(ring, pocket.ValueRO.Radius);
                }
            }
            Reach = FlightView.Reach(moving ? flight.Shape : new OrbitShape(orbit.Radius),
                moving ? flight.Arrival.Radius : 0, ring);
        }

        private void UpdateBurn(Entity entity)
        {
            SystemAPI.TryGetComponent<EngineExhaust>(entity, out var exhaust);
            var flight = SystemAPI.GetComponent<OrbitTransfer>(entity);
            Running = SystemAPI.GetSingleton<GameDynamics>().DeltaTime > 0 && EnergyPercent > 0;
            Burning = Running && (flight.Burning || exhaust.Remaining > 0);
            Ignition = flight.BurnDeltaV;
        }

        // Sales and refits. Returns true if either is news.
        private bool ReadBusiness(Entity entity, in Collector ship)
        {
            SystemAPI.TryGetComponent<PreviousFit>(entity, out var before);
            SystemAPI.TryGetComponent<ShipFuel>(entity, out var fuel);
            var flights = ShipSpecs.Flights(fuel.Capacity);
            var designed = SystemAPI.HasComponent<ShipDesign>(entity);
            var changed = ship.LastSale.Number != Sale.Number || ship.Berthed != Berthed || designed != _designed ||
                before.Sale != Before.Sale || before.CargoCapacity != Before.CargoCapacity ||
                before.FlightsPerRefuel != Before.FlightsPerRefuel || flights != FlightsPerRefuel;
            Sale = ship.LastSale;
            Berthed = ship.Berthed;
            Before = before;
            FlightsPerRefuel = flights;
            _designed = designed;
            return changed;
        }

        private void UpdateExposure(Unity.Mathematics.float3 center, float range)
        {
            if (range > 0)
            {
                foreach (var (body, shadow) in SystemAPI.Query<RefRO<Orbitable>, RefRO<ShadowCaster>>())
                {
                    if (body.ValueRO.Available)
                    {
                        Exposure.Include(body.ValueRO.Center - center, shadow.ValueRO.Radius);
                    }
                }
            }
            Exposure.Sample();
        }

        private void UpdateMeters(Entity entity, bool hasSun)
        {
            var fuel = SystemAPI.GetComponent<ShipFuel>(entity);
            var percent = fuel.Capacity > 0 ? (int)(100 * fuel.Remaining / fuel.Capacity + 1e-8) : 0;
            if (percent != FuelPercent)
            {
                FuelPercent = percent;
                FuelChanged?.Invoke(percent);
            }
            var battery = SystemAPI.GetComponent<ShipEnergy>(entity);
            var charge = Percent(battery);
            // Suspended orbital ancestry freezes the last battery reading.
            var sunlit = hasSun && battery.Sunlit;
            if (charge != EnergyPercent || sunlit != Sunlit)
            {
                EnergyPercent = charge;
                Sunlit = sunlit;
                EnergyChanged?.Invoke();
            }
        }

        private Orbiter ReadDestination(Collector order, Entity entity)
        {
            var target = order.Target;
            if (target == Entity.Null || !SystemAPI.TryGetComponent<GarbagePatch>(target, out var patch) ||
                !SystemAPI.TryGetComponent<Orbiter>(target, out var station))
            {
                return default;
            }
            if (!order.VisitingDepot && order.Phase != CollectionPhase.FlyingToBuyer)
            {
                return patch.PocketOrbit(station);
            }
            if (!SystemAPI.TryGetComponent<GarbageSpawnControl>(target, out var source))
            {
                return default;
            }
            var reach = SystemAPI.TryGetComponent<ShipDesign>(entity, out var design) ? design.Reach : 0;
            if (order.VisitingDepot)
            {
                return SystemAPI.TryGetComponent<FuelDepot>(source.Station, out var depot) ? depot.Berth(station, reach) : default;
            }
            return SystemAPI.TryGetComponent<CargoBuyer>(source.Station, out var buyer) ? buyer.Berth(station, reach) : default;
        }
    }
}
