using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;

namespace SpaceJunkyard.World.Ships
{
    // A habitat berth while its ship is being changed. The simulation clock stands still as long as this exists.
    internal struct RefitBay : IComponentData
    {
        public Entity Ship;
        // Each visit pays for one design.
        public bool Paid;

        internal static bool TryOpen(EntityManager manager, Entity ship)
        {
            using var bays = manager.CreateEntityQuery(typeof(RefitBay));
            if (!bays.IsEmpty || !Admits(manager, ship))
            {
                return false;
            }
            manager.AddComponentData(manager.CreateEntity(), new RefitBay { Ship = ship });
            return true;
        }

        // A paid design stays until its ship wears it. Any other request leaves with the bay.
        internal static void Close(EntityManager manager)
        {
            using var bays = manager.CreateEntityQuery(typeof(RefitBay));
            manager.DestroyEntity(bays);
            using var requests = manager.CreateEntityQuery(typeof(ShipRefit));
            using var waiting = requests.ToEntityArray(Allocator.Temp);
            foreach (var request in waiting)
            {
                if (!manager.GetComponentData<ShipRefit>(request).Accepted)
                {
                    manager.DestroyEntity(request);
                }
            }
        }

        internal static bool Admits(EntityManager manager, Entity ship)
        {
            return manager.HasComponent<Collector>(ship) && manager.IsEnabled(ship) &&
                Block(manager, ship, StationBerth.At(manager, ship, manager.GetComponentData<OrbitTransfer>(ship)).Habitat) == OrderBlock.None;
        }

        internal static OrderBlock Block(EntityManager manager, Entity ship, Entity habitat)
        {
            var flight = manager.GetComponentData<OrbitTransfer>(ship);
            var powered = manager.GetComponentData<ShipEnergy>(ship).Powered;
            if (flight.StoppedByBattery(powered))
            {
                return OrderBlock.NoEnergy;
            }
            if (!powered || flight.Remaining > 0 || manager.GetComponentData<Collector>(ship).Phase != CollectionPhase.Idle ||
                manager.GetComponentData<CollectRequest>(ship).Pending)
            {
                return OrderBlock.Busy;
            }
            if (habitat == Entity.Null)
            {
                return OrderBlock.NeedHabitat;
            }
            if (manager.GetComponentData<ShipCargo>(ship).Count != 0)
            {
                return OrderBlock.HoldNotEmpty;
            }
            return manager.HasComponent<ShipDesign>(ship) ? OrderBlock.None : OrderBlock.NoDesign;
        }
    }

    // A changed design waiting for the habitat's answer.
    internal struct ShipRefit : IComponentData
    {
        public Deal Deal;
        public Entity Ship;
        public ShipName Name;
        public ShipSpecs Specs;

        internal readonly bool Accepted => Deal.Accepted;
        internal readonly bool Refused => Deal.Refused;

        internal static Entity Request(EntityManager manager, ShipRefit refit)
        {
            using var waiting = manager.CreateEntityQuery(typeof(ShipRefit));
            manager.DestroyEntity(waiting);
            refit.Deal = Ledger.Ask(manager);
            var request = manager.CreateEntity();
            manager.AddComponentData(request, refit);
            return request;
        }

        // With the berths of the new design, which may be larger.
        internal readonly bool CanFly(EntityManager manager, Entity request)
        {
            var fuel = manager.GetComponentData<ShipFuel>(Ship).Resize(Specs.FuelCapacity);
            var reach = StationBerth.Reach(manager, request);
            var cells = manager.GetComponentData<ShipCargo>(Ship).Count;
            return Specs.Flightworthy && FirstTrip.CanFinish(Specs, reach) && FirstTrip.CanReachDepot(Specs, fuel, cells, reach) &&
                cells <= Specs.CargoCapacity;
        }

        internal readonly void Fit(EntityManager manager, Entity request)
        {
            var habitat = StationBerth.At(manager, Ship, manager.GetComponentData<OrbitTransfer>(Ship)).Habitat;
            manager.AddComponentData(Ship, new LastRefit { Sale = manager.GetComponentData<Collector>(Ship).LastSale.Number });
            manager.SetComponentData(Ship, Name);
            Specs.Refit(manager, Ship);
            ShipDesign.Copy(manager, request, Ship);
            StationBerth.Moor(manager, Ship, habitat);
        }
    }

    internal struct LastRefit : IComponentData
    {
        // The latest sale when the ship was refitted. Its receipt is old news.
        public int Sale;
    }
}
