using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Dynamics.Orbiting;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // Serialized on each module. Keep these values stable when the catalogue grows.
    internal enum PartKind
    {
        None = 0,
        Drive = 1,
        Tanks = 2,
        Solar = 3,
        Scoop = 4,
        Holds = 5,
        Beam = 6
    }

    // Zero means the module does not provide that capability.
    [Serializable]
    internal struct ShipModule
    {
        [Tooltip("Written to player saves. Never rename or reuse an ID.")]
        public string Id;
        public bool Root;
        public PartKind Kind;
        [Min(0)] public int Price;
        [Min(0), Tooltip("In tonnes, without fuel or cargo.")] public float Weight;
        [Min(0)] public int CargoCapacity;
        [Min(0)] public float SecondsPerPiece;
        [Min(0)] public float BurnSeconds;
        [Min(0)] public float FuelCapacity;
        [Min(0)] public float EnergyCapacity;
        [Min(0)] public float SolarChargePerSecond;
        [Min(0)] public float ShadowDrainPerSecond;
        [Min(0)] public float PanelFoldSeconds;

        // The hull is always soft. Panels unfold, so they stay separate from the clay.
        internal readonly bool HasJoin => !Root && PanelFoldSeconds <= 0;
    }

    internal sealed class ShipCatalog : ScriptableObject
    {
        [SerializeField] private ShipModule[] _modules = Array.Empty<ShipModule>();
        [SerializeField] private Economy _economy;

        internal ReadOnlySpan<ShipModule> Modules => _modules;
        internal ShipWeight Weight => _economy.Weight;
        internal float IgnitionEnergy => _economy.IgnitionEnergy;

        internal bool TryFind(string id, out ShipModule module)
        {
            foreach (var candidate in _modules)
            {
                if (candidate.Id == id)
                {
                    module = candidate;
                    return true;
                }
            }
            module = default;
            return false;
        }

        // The one part that every ship starts from.
        internal string Hull()
        {
            return Array.Find(_modules, module => module.Root).Id;
        }

        // For each need the first part that meets it on a bare hull, in the order of the catalogue.
        internal List<string> Fillers(ShipNeeds missing)
        {
            var hull = new ShipSpecs();
            hull.Add(Array.Find(_modules, module => module.Root));
            var ids = new List<string>();
            foreach (var module in _modules)
            {
                var specs = hull;
                specs.Add(module);
                if (!module.Root && (missing & ~specs.Missing) != 0)
                {
                    ids.Add(module.Id);
                    missing &= specs.Missing;
                }
            }
            return ids;
        }
    }
}
