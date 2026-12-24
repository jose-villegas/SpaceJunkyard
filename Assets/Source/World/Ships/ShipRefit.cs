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

        // Only a paid-off ship that still waits in the buyer's berth, never one with an order to finish.
        internal static bool Admits(EntityManager manager, Entity ship)
        {
            return manager.Exists(ship) && manager.IsEnabled(ship) && manager.HasComponent<ShipDesign>(ship) &&
                StationBerth.Waiting(manager, ship) &&
                manager.GetComponentData<ShipEnergy>(ship).Powered &&
                !manager.GetComponentData<CollectRequest>(ship).Pending;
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
            manager.AddComponentData(Ship, new PreviousFit
            {
                Sale = manager.GetComponentData<Collector>(Ship).LastSale.Number,
                CargoCapacity = manager.GetComponentData<ShipCargo>(Ship).Capacity,
                FlightsPerRefuel = ShipSpecs.Of(manager, Ship).FlightsPerRefuel
            });
            manager.SetComponentData(Ship, Name);
            Specs.Refit(manager, Ship);
            ShipDesign.Copy(manager, request, Ship);
            StationBerth.Moor(manager, Ship);
        }
    }

    // The capabilities a refit replaced, so the next flight can be compared with the last one.
    internal struct PreviousFit : IComponentData
    {
        // The latest sale when the ship was refitted.
        public int Sale;
        public int CargoCapacity;
        public int FlightsPerRefuel;
    }
}
