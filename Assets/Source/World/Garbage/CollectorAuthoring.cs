using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.World.Garbage
{
    public struct ShipName : IComponentData
    {
        public FixedString64Bytes Value;

        internal static ShipName From(string text)
        {
            var name = new ShipName();
            FixedStringMethods.CopyFromTruncated(ref name.Value, text);
            return name;
        }
    }

    [RequireComponent(typeof(OrbiterAuthoring))]
    public sealed class CollectorAuthoring : MonoBehaviour
    {
        internal const float DefaultFoldSeconds = 8;

        [SerializeField] private string _shipName = "Mochi";
        [SerializeField, Min(1)] private int _cargoCapacity = 24;
        [SerializeField, Min(0.01f)] private float _secondsPerPiece = 0.3f;
        [SerializeField, Min(0.1f)] private float _burnSeconds = 8;
        [SerializeField, Min(0.001f)] private float _fuelCapacity = 0.15f;
        [SerializeField, Min(0.1f), Tooltip("In tonnes, without fuel or cargo.")] private float _dryWeight = 7.6f;
        [SerializeField] private Economy _economy;
        [SerializeField, Min(1)] private float _energyCapacity = 180;
        [SerializeField, Min(0.01f)] private float _solarChargePerSecond = 2;
        [SerializeField, Min(0.01f)] private float _shadowDrainPerSecond = 1;
        [SerializeField, Min(0.1f)] private float _panelFoldSeconds = DefaultFoldSeconds;

        private sealed class Baker : Baker<CollectorAuthoring>
        {
            public override void Bake(CollectorAuthoring authoring)
            {
                var ship = GetEntity(TransformUsageFlags.Dynamic);
                var economy = DependsOn(authoring._economy);
                if (economy == null)
                {
                    Debug.LogError($"{authoring.name} needs the Economy asset to know what flights cost.", authoring);
                    return;
                }
                var weight = economy.Weight;
                weight.Dry = authoring._dryWeight;
                var specs = new ShipSpecs
                {
                    Weight = weight,
                    CargoCapacity = Mathf.Max(1, authoring._cargoCapacity),
                    SecondsPerPiece = authoring._secondsPerPiece,
                    BurnSeconds = authoring._burnSeconds,
                    FuelCapacity = authoring._fuelCapacity,
                    EnergyCapacity = authoring._energyCapacity,
                    SolarChargePerSecond = authoring._solarChargePerSecond,
                    ShadowDrainPerSecond = authoring._shadowDrainPerSecond,
                    PanelFoldSeconds = authoring._panelFoldSeconds,
                    IgnitionEnergy = economy.IgnitionEnergy
                };
                AddComponent(ship, ShipName.From(authoring._shipName));
                AddComponent<OrbitTransfer>(ship);
                AddComponent(ship, specs.Fuel);
                AddComponent(ship, specs.Weight);
                AddComponent(ship, specs.Energy);
                AddComponent<CollectRequest>(ship);
                AddComponent(ship, specs.Cargo);
                AddComponent(ship, specs.Collector);
            }
        }
    }
}
