using System;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // Authored ships and player blueprints both become flight components here.
    internal struct ShipSpecs
    {
        public int Price;
        public int CargoCapacity;
        public float SecondsPerPiece;
        public float BurnSeconds;
        public float FuelCapacity;
        public float EnergyCapacity;
        public float SolarChargePerSecond;
        public float ShadowDrainPerSecond;
        public float PanelFoldSeconds;

        internal readonly ShipCargo Cargo => new() { Capacity = CargoCapacity };
        internal readonly ShipFuel Fuel => new(FuelCapacity);
        internal readonly ShipEnergy Energy =>
            new(EnergyCapacity, SolarChargePerSecond, ShadowDrainPerSecond, PanelFoldSeconds);
        internal readonly Collector Collector => new() { SecondsPerPiece = SecondsPerPiece, BurnSeconds = BurnSeconds };

        // A draft may still lack a capability that the simulation divides by or waits for.
        internal readonly bool Flightworthy =>
            CargoCapacity > 0 && SecondsPerPiece > 0 && BurnSeconds > 0 && FuelCapacity > 0 &&
            EnergyCapacity > 0 && SolarChargePerSecond > 0 && ShadowDrainPerSecond > 0;

        internal void Add(in ShipModule module)
        {
            Price += module.Price;
            CargoCapacity += module.CargoCapacity;
            SecondsPerPiece = Share(SecondsPerPiece, module.SecondsPerPiece);
            BurnSeconds = Share(BurnSeconds, module.BurnSeconds);
            FuelCapacity += module.FuelCapacity;
            EnergyCapacity += module.EnergyCapacity;
            SolarChargePerSecond += module.SolarChargePerSecond;
            ShadowDrainPerSecond += module.ShadowDrainPerSecond;
            PanelFoldSeconds = math.max(PanelFoldSeconds, module.PanelFoldSeconds);
        }

        // Start a fresh flight with full tanks, an empty hold and no orders. Orbit and visuals stay with the caller.
        internal readonly void Outfit(EntityManager manager, Entity ship, string name)
        {
            if (!Flightworthy)
            {
                throw new InvalidOperationException($"'{name}' is missing a module it needs to fly.");
            }
            manager.AddComponentData(ship, ShipName.From(name));
            manager.AddComponentData(ship, Cargo);
            manager.AddComponentData(ship, Fuel);
            manager.AddComponentData(ship, Energy);
            manager.AddComponentData(ship, Collector);
            manager.AddComponentData(ship, default(OrbitTransfer));
            manager.AddComponentData(ship, default(CollectRequest));
        }

        // Modules working side by side divide the time: two 16 s motors finish a burn in 8 s.
        private static float Share(float a, float b)
        {
            return a <= 0 ? b : b <= 0 ? a : a * b / (a + b);
        }
    }
}
