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
        public Entity Ship;
        public ShipName Name;
        public ShipSpecs Specs;
        public bool Accepted;
        public bool Refused;

        internal static Entity Request(EntityManager manager, in ShipRefit refit)
        {
            using var waiting = manager.CreateEntityQuery(typeof(ShipRefit));
            manager.DestroyEntity(waiting);
            var request = manager.CreateEntity();
            manager.AddComponentData(request, refit);
            return request;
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

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(ShipLaunchSystem))]
    internal partial struct ShipRefitSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<ShipRefit>();
            state.RequireForUpdate<GameResources>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var request = SystemAPI.GetSingletonEntity<ShipRefit>();
            var refit = SystemAPI.GetComponent<ShipRefit>(request);
            if (refit.Accepted || refit.Refused)
            {
                return;
            }
            refit.Accepted = TryPay(ref state, refit, request);
            refit.Refused = !refit.Accepted;
            SystemAPI.SetComponent(request, refit);
            if (refit.Accepted)
            {
                Fit(state.EntityManager, refit, request);
            }
        }

        // The only place that charges for a refit. The yard checks the same things, but this one decides.
        private bool TryPay(ref SystemState state, in ShipRefit refit, Entity request)
        {
            var manager = state.EntityManager;
            if (!SystemAPI.TryGetSingletonRW<RefitBay>(out var bay) || bay.ValueRO.Paid ||
                bay.ValueRO.Ship != refit.Ship || !RefitBay.Admits(manager, refit.Ship) || !CanFly(manager, refit, request))
            {
                return false;
            }
            ref var resources = ref SystemAPI.GetSingletonRW<GameResources>().ValueRW;
            var budget = new YardBudget(resources.Cash, manager.GetComponentData<ShipDesign>(refit.Ship).Price);
            if (budget.Over(refit.Specs.Price) > 0)
            {
                return false;
            }
            resources.Cash = budget.Left(refit.Specs.Price);
            bay.ValueRW.Paid = true;
            return true;
        }

        // With the berths of the new design, which may be larger.
        private static bool CanFly(EntityManager manager, in ShipRefit refit, Entity request)
        {
            var specs = refit.Specs;
            var fuel = manager.GetComponentData<ShipFuel>(refit.Ship).Resize(specs.FuelCapacity);
            var reach = StationBerth.Reach(manager, request);
            return specs.Flightworthy && FirstTrip.CanFinish(specs, reach) && FirstTrip.CanReachDepot(specs, fuel, reach) &&
                manager.GetComponentData<ShipCargo>(refit.Ship).Count <= specs.CargoCapacity;
        }

        private static void Fit(EntityManager manager, in ShipRefit refit, Entity request)
        {
            var ship = refit.Ship;
            manager.AddComponentData(ship, new PreviousFit
            {
                Sale = manager.GetComponentData<Collector>(ship).LastSale.Number,
                CargoCapacity = manager.GetComponentData<ShipCargo>(ship).Capacity,
                FlightsPerRefuel = ShipSpecs.Flights(manager.GetComponentData<ShipFuel>(ship).Capacity)
            });
            manager.SetComponentData(ship, refit.Name);
            refit.Specs.Refit(manager, ship);
            ShipDesign.Copy(manager, request, ship);
            StationBerth.Moor(manager, ship);
        }
    }
}
