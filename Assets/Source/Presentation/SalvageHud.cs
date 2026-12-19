using Shared.Localization;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    [RequireComponent(typeof(UIDocument))]
    internal sealed class SalvageHud : MonoBehaviour
    {
        private static readonly int[] Rates = { 1, 10, 30, 120 };
        [SerializeField] private UIDocument _resources;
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
        private Label _cash;
        private Label _status;
        private VisualElement _fuel;
        private VisualElement _fill;
        private Label _percent;
        private OrbitMap _map;
        private System.IDisposable _language;
        private ILocalizer _text;
        private string _message;

        private void OnEnable()
        {
            _bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            var commands = GetComponent<UIDocument>().rootVisualElement;
            _selection = commands.Q("selection-panel");
            _name = _selection.Q<Label>("ship-name");
            _orbitToggle = _selection.Q<Button>("orbit-toggle");
            _orbitPanel = commands.Q("orbit-panel");
            _targetKey = _orbitPanel.Q("target-key");
            _orbitToggle.clicked += ToggleOrbit;
            SetOrbitVisible(false);
            _collect = _selection.Q<Button>("collect");
            var simulation = commands.Q("simulation-panel");
            for (var i = 0; i < Rates.Length; i++)
            {
                var rate = Rates[i];
                _speeds[i] = simulation.Q<Button>($"speed-{rate}");
                _requests[i] = () => _bridge.RequestSpeed(rate);
                _speeds[i].clicked += _requests[i];
            }
            _cash = _resources.rootVisualElement.Q<Label>("cash");
            _status = _selection.Q<Label>("status");
            _fuel = _selection.Q("fuel");
            _fill = _fuel.Q("fuel-fill");
            _percent = _fuel.Q<Label>("fuel-percent");
            _message = null;
            _map = new OrbitMap(_orbitPanel);
            _language = GameLanguage.Watch(Translate);
            _collect.clicked += _bridge.RequestCollection;
            _bridge.CashChanged += ShowCash;
            _bridge.SelectionChanged += ShowSelection;
            _bridge.FuelChanged += ShowFuel;
            _bridge.SpeedChanged += ShowSpeed;
            _bridge.OrbitChanged += ShowFlight;
            ShowSpeed(_bridge.Speed);
            ShowCash(_bridge.Cash);
            ShowSelection();
            ShowFuel(_bridge.FuelPercent);
        }

        private void OnDisable()
        {
            _language.Dispose();
            _orbitToggle.clicked -= ToggleOrbit;
            _collect.clicked -= _bridge.RequestCollection;
            _bridge.CashChanged -= ShowCash;
            _bridge.SelectionChanged -= ShowSelection;
            _bridge.FuelChanged -= ShowFuel;
            _bridge.SpeedChanged -= ShowSpeed;
            _bridge.OrbitChanged -= ShowFlight;
            _map.Dispose();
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
            _fuel.Q<Label>("fuel-label").text = text.Get("hud.fuel");
            _orbitToggle.tooltip = text.Get("hud.orbit");
            _orbitPanel.Q<Label>("current").text = "- - -  " + text.Get("hud.current");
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
            _cash.text = $"${cash}";
        }

        private void ShowSelection()
        {
            var selected = _bridge.Selected != Entity.Null;
            if (_shownShip != _bridge.Selected)
            {
                _shownShip = _bridge.Selected;
                SetOrbitVisible(false);
            }
            _name.text = _bridge.SelectedName;
            _selection.style.display = selected ? DisplayStyle.Flex : DisplayStyle.None;
            _collect.SetEnabled(selected && _bridge.Phase == CollectionPhase.Idle);
        }

        private void ToggleOrbit()
        {
            SetOrbitVisible(!_orbitVisible && _shownShip != Entity.Null);
        }

        private void SetOrbitVisible(bool visible)
        {
            _orbitVisible = visible;
            _orbitToggle.EnableInClassList("active", visible);
            _orbitPanel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ShowFuel(int percent)
        {
            _percent.text = $"{percent}%";
            _fill.style.width = Length.Percent(percent);
            _fill.style.backgroundColor = percent <= 20
                ? (Color)new Color32(255, 169, 80, 255)
                : (Color)new Color32(137, 235, 222, 255);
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
                _map.Show(orbit, flight, _bridge.Destination, phase == CollectionPhase.Collecting);
            }
        }

        private static string Activity(Orbiter orbit, OrbitTransfer flight, CollectionPhase phase)
        {
            if (orbit.Radius == 0)
            {
                return "hud.none";
            }
            if (flight.Remaining > 0)
            {
                return phase == CollectionPhase.FlyingToDepot ? "hud.depot" : "hud.matching";
            }
            return phase switch
            {
                CollectionPhase.Searching => "hud.search",
                CollectionPhase.WaitingForDebris => "hud.wait",
                CollectionPhase.Collecting => "hud.collecting",
                CollectionPhase.FlyingToDepot => "hud.depot",
                CollectionPhase.Refueling => "hud.refueling",
                CollectionPhase.NoFuelRoute => "hud.noFuelRoute",
                _ => "hud.idle"
            };
        }
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class SalvageHudSystem : SystemBase
    {
        internal event System.Action<long> CashChanged;
        internal event System.Action SelectionChanged;
        internal event System.Action<int> FuelChanged;
        internal event System.Action<int> SpeedChanged;
        internal event System.Action<Vector3, Orbiter, OrbitTransfer> OrbitChanged;
        internal int Speed { get; private set; } = 1;
        internal long Cash { get; private set; }
        internal int FuelPercent { get; private set; }
        internal Orbiter Destination { get; private set; }
        internal CollectionPhase Phase { get; private set; }
        internal Entity Selected { get; private set; }
        internal string SelectedName { get; private set; }

        protected override void OnUpdate()
        {
            UpdateGlobals();
            SystemAPI.TryGetSingleton<ShipSelection>(out var selection);
            var entity = selection.Resolve(EntityManager);
            if (entity == Entity.Null)
            {
                if (Selected != Entity.Null)
                {
                    Selected = Entity.Null;
                    SelectedName = null;
                    Destination = default;
                    Phase = default;
                    SelectionChanged?.Invoke();
                    OrbitChanged?.Invoke(default, default, default);
                }
                return;
            }
            UpdateSelection(entity);
        }

        internal void RequestSpeed(int rate)
        {
            SystemAPI.GetSingletonRW<GameDynamics>().ValueRW.RequestedSpeed = rate;
        }

        internal void RequestCollection()
        {
            if (Selected != Entity.Null && SystemAPI.TryGetSingleton<ShipSelection>(out var selection) &&
                selection.Resolve(EntityManager) == Selected && SystemAPI.HasComponent<CollectRequest>(Selected))
            {
                var request = SystemAPI.GetComponentRW<CollectRequest>(Selected);
                request.ValueRW.Pending = true;
            }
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
        }

        private void UpdateSelection(Entity entity)
        {
            var ship = SystemAPI.GetComponent<Collector>(entity);
            var fuel = SystemAPI.GetComponent<ShipFuel>(entity);
            var percent = fuel.Capacity > 0 ? (int)(100 * fuel.Remaining / fuel.Capacity + 1e-8) : 0;
            if (percent != FuelPercent)
            {
                FuelPercent = percent;
                FuelChanged?.Invoke(percent);
            }
            if (entity != Selected || ship.Phase != Phase)
            {
                if (entity != Selected)
                {
                    SelectedName = SystemAPI.TryGetComponent<ShipName>(entity, out var name) ? name.Value.ToString() : null;
                }
                Selected = entity;
                Phase = ship.Phase;
                SelectionChanged?.Invoke();
            }
            if (OrbitChanged != null)
            {
                var orbit = SystemAPI.GetComponent<Orbiter>(entity);
                Destination = ReadDestination(ship.Target, ship.VisitingDepot);
                var position = SystemAPI.GetComponent<LocalToWorld>(entity).Position;
                var center = position - orbit.CalculateCurrentEllipticalPosition(default);
                OrbitChanged(center, orbit, SystemAPI.GetComponent<OrbitTransfer>(entity));
            }
        }

        private Orbiter ReadDestination(Entity target, bool visitingDepot)
        {
            if (target == Entity.Null || !SystemAPI.TryGetComponent<GarbagePatch>(target, out var patch) ||
                !SystemAPI.TryGetComponent<Orbiter>(target, out var station))
            {
                return default;
            }
            if (!visitingDepot)
            {
                return patch.PocketOrbit(station);
            }
            return SystemAPI.TryGetComponent<GarbageSpawnControl>(target, out var source) &&
                SystemAPI.TryGetComponent<FuelDepot>(source.Station, out var depot) ? depot.Berth(station) : default;
        }
    }
}
