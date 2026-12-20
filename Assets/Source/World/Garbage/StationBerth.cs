using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Garbage
{
    // Which stations are open and who is docked there, as of now. Sales and refits follow the same rules.
    internal static class StationBerth
    {
        // Idle in the berth of the habitat that made the last payment.
        internal static bool Waiting(EntityManager manager, Entity ship)
        {
            var order = manager.GetComponentData<Collector>(ship);
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            return order.Phase == CollectionPhase.Idle &&
                manager.HasComponent<Orbitable>(body) && manager.GetComponentData<Orbitable>(body).Available &&
                TryBuyer(manager, order.LastSale.Buyer, out var berth, out _) &&
                InFormation(manager.GetComponentData<Orbiter>(ship), berth);
        }

        internal static bool TryBuyer(EntityManager manager, Entity anchor, out Orbiter berth, out CargoBuyer buyer)
        {
            buyer = default;
            berth = default;
            if (!Online(manager, anchor, out var source) || !manager.HasComponent<CargoBuyer>(source.Station))
            {
                return false;
            }
            buyer = manager.GetComponentData<CargoBuyer>(source.Station);
            berth = buyer.Berth(manager.GetComponentData<Orbiter>(anchor));
            return buyer.Price > 0;
        }

        internal static bool Online(EntityManager manager, Entity anchor, out GarbageSpawnControl source)
        {
            source = default;
            if (!manager.HasComponent<GarbageSpawnControl>(anchor))
            {
                return false;
            }
            source = manager.GetComponentData<GarbageSpawnControl>(anchor);
            return !manager.HasComponent<Disabled>(anchor) &&
                manager.HasComponent<LocalTransform>(source.Station) && !manager.HasComponent<Disabled>(source.Station) &&
                manager.HasComponent<Orbiter>(anchor) &&
                manager.HasComponent<GarbagePatch>(anchor) && manager.GetComponentData<GarbagePatch>(anchor).IsActive;
        }

        internal static bool InFormation(Orbiter ship, Orbiter berth)
        {
            return math.abs(ship.Radius - berth.Radius) < 1e-5 &&
                math.cos(ship.CurrentAngle - berth.CurrentAngle) > 1 - 1e-8;
        }
    }
}
