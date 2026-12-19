using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    [RequireComponent(typeof(UIDocument))]
    internal sealed class SalvageHud : MonoBehaviour
    {
        [SerializeField] private UIDocument _resources;
        private SalvageHudSystem _bridge;
        private Button _collect;
        private Label _cash;
        private Label _status;
        private VisualElement _legend;

        private void OnEnable()
        {
            _bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            _collect = GetComponent<UIDocument>().rootVisualElement.Q<Button>("collect");
            _cash = _resources.rootVisualElement.Q<Label>("cash");
            _status = _resources.rootVisualElement.Q<Label>("status");
            _legend = _resources.rootVisualElement.Q("orbit-key");
            _collect.clicked += _bridge.RequestCollection;
            _bridge.Changed += Show;
            Show(_bridge.Snapshot);
        }

        private void OnDisable()
        {
            _collect.clicked -= _bridge.RequestCollection;
            _bridge.Changed -= Show;
        }

        private void Show(Collector ship)
        {
            _cash.text = $"${ship.Cash}";
            var selected = ship.Body != Entity.Null;
            _status.text = !selected ? "No ship selected" : ship.Phase switch
            {
                CollectionPhase.Searching => "Scanning for debris",
                CollectionPhase.WaitingForBurn => "Waiting for burn",
                CollectionPhase.Transferring => "Matching orbit",
                CollectionPhase.Collecting => "Collecting debris",
                _ => "In orbit"
            };
            _legend.style.display = ship.Target != Entity.Null && ship.Phase != CollectionPhase.Collecting
                ? DisplayStyle.Flex : DisplayStyle.None;
            _collect.SetEnabled(selected && ship.Phase == CollectionPhase.Idle);
        }
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class SalvageHudSystem : SystemBase
    {
        internal event System.Action<Collector> Changed;
        internal event System.Action<Vector3, Orbiter, OrbitTransfer> OrbitChanged;
        internal Collector Snapshot { get; private set; }
        internal Entity Selected { get; private set; }

        protected override void OnUpdate()
        {
            SystemAPI.TryGetSingleton<ShipSelection>(out var selection);
            var entity = selection.Resolve(EntityManager);
            if (entity == Entity.Null)
            {
                if (Selected != Entity.Null)
                {
                    Selected = Entity.Null;
                    Snapshot = default;
                    Changed?.Invoke(default);
                    OrbitChanged?.Invoke(default, default, default);
                }
                return;
            }

            var ship = SystemAPI.GetComponent<Collector>(entity);
            if (entity != Selected || ship.Phase != Snapshot.Phase || ship.Cash != Snapshot.Cash)
            {
                Selected = entity;
                Snapshot = ship;
                Changed?.Invoke(ship);
            }
            if (OrbitChanged != null)
            {
                var orbit = SystemAPI.GetComponent<Orbiter>(entity);
                var position = SystemAPI.GetComponent<LocalToWorld>(entity).Position;
                var center = position - orbit.CalculateCurrentEllipticalPosition(default);
                OrbitChanged(center, orbit, SystemAPI.GetComponent<OrbitTransfer>(entity));
            }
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
    }
}
