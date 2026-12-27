using System;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    [Flags]
    internal enum ShipNeeds
    {
        None = 0,
        Drive = 1,
        Fuel = 2,
        Power = 4,
        Collector = 8,
        Hold = 16,
        // It has engines, but no way to push without turning the ship.
        Balance = 32
    }

    // A ship from a saved game whose parts no longer make one that can fly, since the game was updated. It ends its flight and
    // goes to a habitat with borrowed equipment, then waits there for a refit.
    internal struct Grounded : IComponentData
    {
    }

    // Authored ships and player blueprints both become flight components here.
    internal struct ShipSpecs
    {
        // The change of speed for one flight from the parking orbit to the first debris ring.
        internal const double FirstFlight = 0.0374231;

        public int Price;
        public ShipWeight Weight;
        public int CargoCapacity;
        public float SecondsPerPiece;
        public float BurnSeconds;
        public float FuelCapacity;
        public float EnergyCapacity;
        public float SolarChargePerSecond;
        public float ShadowDrainPerSecond;
        public float PanelFoldSeconds;
        public float IgnitionEnergy;
        public bool Unbalanced;

        internal readonly ShipCargo Cargo => new() { Capacity = CargoCapacity };
        internal readonly ShipFuel Fuel => new(FuelCapacity);
        internal readonly ShipEnergy Energy =>
            new(EnergyCapacity, SolarChargePerSecond, ShadowDrainPerSecond, PanelFoldSeconds) { Ignition = IgnitionEnergy };
        internal readonly Collector Collector => new() { SecondsPerPiece = SecondsPerPiece, BurnSeconds = BurnSeconds };

        // A draft may still lack a capability that the simulation divides by or waits for.
        internal readonly ShipNeeds Missing =>
            (BurnSeconds > 0 ? 0 : Unbalanced ? ShipNeeds.Balance : ShipNeeds.Drive) |
            (FuelCapacity > 0 ? 0 : ShipNeeds.Fuel) |
            // A battery too small for the two burns of a trip would never let the ship leave.
            (EnergyCapacity > 0 && EnergyCapacity >= 2 * IgnitionEnergy && SolarChargePerSecond > 0 && ShadowDrainPerSecond > 0 ? 0 : ShipNeeds.Power) |
            (SecondsPerPiece > 0 ? 0 : ShipNeeds.Collector) |
            (CargoCapacity > 0 ? 0 : ShipNeeds.Hold);
        internal readonly bool Flightworthy => Missing == ShipNeeds.None;
        // With a full hold, as every figure of the yard. An empty ship does better.
        internal readonly int FlightsPerRefuel => Flights(Weight, FuelCapacity, CargoCapacity);
        internal readonly double FullRange => Weight.Range(CargoCapacity, FuelCapacity);
        // As heavy as the ship gets.
        internal readonly double FullBurnSeconds => Weight.BurnSeconds(BurnSeconds, CargoCapacity, FuelCapacity);

        internal static int Flights(in ShipWeight weight, double fuelCapacity, int cargoCapacity)
        {
            return (int)(weight.Range(cargoCapacity, fuelCapacity) / FirstFlight);
        }

        // What a ship in service was built to do.
        internal static ShipSpecs Of(EntityManager manager, Entity ship)
        {
            var energy = manager.GetComponentData<ShipEnergy>(ship);
            var collector = manager.GetComponentData<Collector>(ship);
            return new ShipSpecs
            {
                Price = manager.HasComponent<ShipDesign>(ship) ? manager.GetComponentData<ShipDesign>(ship).Price : 0,
                Weight = manager.GetComponentData<ShipWeight>(ship),
                CargoCapacity = manager.GetComponentData<ShipCargo>(ship).Capacity,
                SecondsPerPiece = collector.SecondsPerPiece,
                BurnSeconds = collector.BurnSeconds,
                FuelCapacity = (float)manager.GetComponentData<ShipFuel>(ship).Capacity,
                EnergyCapacity = (float)energy.Capacity,
                SolarChargePerSecond = energy.ChargeRate,
                ShadowDrainPerSecond = energy.DrainRate,
                PanelFoldSeconds = (float)energy.FoldSeconds,
                IgnitionEnergy = (float)energy.Ignition
            };
        }

        // Whatever this ship lacks comes from another one.
        internal readonly ShipSpecs Borrow(in ShipSpecs other)
        {
            var missing = Missing;
            var specs = this;
            if ((missing & (ShipNeeds.Drive | ShipNeeds.Balance)) != 0)
            {
                specs.BurnSeconds = other.BurnSeconds;
                specs.Unbalanced = false;
            }
            if ((missing & ShipNeeds.Fuel) != 0)
            {
                specs.FuelCapacity = other.FuelCapacity;
            }
            if ((missing & ShipNeeds.Power) != 0)
            {
                specs.EnergyCapacity = other.EnergyCapacity;
                specs.SolarChargePerSecond = other.SolarChargePerSecond;
                specs.ShadowDrainPerSecond = other.ShadowDrainPerSecond;
            }
            if ((missing & ShipNeeds.Collector) != 0)
            {
                specs.SecondsPerPiece = other.SecondsPerPiece;
            }
            if ((missing & ShipNeeds.Hold) != 0)
            {
                specs.CargoCapacity = other.CargoCapacity;
            }
            return specs;
        }

        internal void Add(in ShipModule module)
        {
            Price += module.Price;
            Weight.Dry += module.Weight;
            CargoCapacity += module.CargoCapacity;
            SecondsPerPiece = Share(SecondsPerPiece, module.SecondsPerPiece);
            BurnSeconds = Share(BurnSeconds, module.BurnSeconds);
            FuelCapacity += module.FuelCapacity;
            EnergyCapacity += module.EnergyCapacity;
            SolarChargePerSecond += module.SolarChargePerSecond;
            ShadowDrainPerSecond += module.ShadowDrainPerSecond;
            PanelFoldSeconds = math.max(PanelFoldSeconds, module.PanelFoldSeconds);
        }

        // Added up, the engines all push at full. Balanced they take longer. A ship without an engine stays one.
        internal void Balance(float burnSeconds)
        {
            if (!(burnSeconds > 0 && math.isfinite(burnSeconds)))
            {
                throw new ArgumentOutOfRangeException(nameof(burnSeconds), burnSeconds, "No burn takes this long.");
            }
            BurnSeconds = BurnSeconds > 0 ? burnSeconds : 0;
        }

        // The engines cannot push without turning the ship.
        internal void Unbalance()
        {
            Unbalanced = BurnSeconds > 0;
            BurnSeconds = 0;
        }

        // Start a fresh flight with full tanks, an empty hold and no orders. Orbit and visuals stay with the caller.
        internal readonly void Outfit(EntityManager manager, Entity ship, string name)
        {
            CheckFlightworthy(name);
            manager.AddComponentData(ship, ShipName.From(name));
            manager.AddComponentData(ship, Cargo);
            manager.AddComponentData(ship, Fuel);
            manager.AddComponentData(ship, Weight);
            manager.AddComponentData(ship, Energy);
            manager.AddComponentData(ship, Collector);
            manager.AddComponentData(ship, default(OrbitTransfer));
            manager.AddComponentData(ship, default(CollectRequest));
        }

        // Changes a ship in service. Cargo, orbit, charge and its place in the berth stay as they are.
        internal readonly void Refit(EntityManager manager, Entity ship)
        {
            CheckFlightworthy(ship.ToString());
            var cargo = Cargo;
            cargo.Count = manager.GetComponentData<ShipCargo>(ship).Count;
            manager.SetComponentData(ship, cargo);
            manager.SetComponentData(ship, manager.GetComponentData<ShipFuel>(ship).Resize(FuelCapacity));
            manager.SetComponentData(ship, Weight);
            manager.SetComponentData(ship, manager.GetComponentData<ShipEnergy>(ship).Fit(Energy));
            var collector = manager.GetComponentData<Collector>(ship);
            collector.SecondsPerPiece = SecondsPerPiece;
            collector.BurnSeconds = BurnSeconds;
            manager.SetComponentData(ship, collector);
            manager.RemoveComponent<Grounded>(ship);
        }

        private readonly void CheckFlightworthy(string name)
        {
            if (!Flightworthy)
            {
                throw new InvalidOperationException($"'{name}' is missing a module it needs to fly.");
            }
        }

        // Modules working side by side divide the time: two 16 s motors finish a burn in 8 s.
        private static float Share(float a, float b)
        {
            return a <= 0 ? b : b <= 0 ? a : a * b / (a + b);
        }
    }
}
