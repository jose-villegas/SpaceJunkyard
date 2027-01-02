using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Garbage
{
    // Which stations are open and who is docked there, as of now. Sales and refits follow the same rules.
    internal static class StationBerth
    {
        // How far a ship may reach from its centre in orbit and still keep its station's own distance. Designs of the old
        // build area reached no farther, except with a part pushed into a corner.
        internal const float SnugReach = 1.5f;

        // How far ahead of its station a ship that reaches this far waits. Ships of the old size keep the station's own
        // distance, larger ones keep as much more as they reach beyond that size.
        internal static double Dock(double distance, float reach)
        {
            return distance + math.max(0, reach - SnugReach);
        }

        // A refit can change the ship's size. It waits on in the berth for its new size, which the paused flight never
        // shows it moving to. Only for a ship that waits in its berth now.
        internal static void Moor(EntityManager manager, Entity ship, Entity? habitat = null)
        {
            var buyer = habitat ?? manager.GetComponentData<Collector>(ship).LastSale.Buyer;
            if (TryBuyer(manager, buyer, Reach(manager, ship), out var berth, out _) &&
                !InFormation(manager.GetComponentData<Orbiter>(ship), berth))
            {
                manager.SetComponentData(ship, berth);
            }
        }

        internal static (Entity Habitat, bool Docked) At(EntityManager manager, Entity ship, in OrbitTransfer flight)
        {
            if (flight.Remaining > 0 || !InOrbit(manager, ship))
            {
                return default;
            }
            var body = manager.GetComponentData<OrbiterPoint>(ship).Body;
            if (!manager.HasBuffer<OrbitalAreaBufferEntry>(body))
            {
                return default;
            }
            var orbit = manager.GetComponentData<Orbiter>(ship);
            var reach = Reach(manager, ship);
            var depot = false;
            foreach (var area in manager.GetBuffer<OrbitalAreaBufferEntry>(body, true))
            {
                if (TryBuyer(manager, area.Entity, reach, out var berth, out _) && InFormation(orbit, berth))
                {
                    return (area.Entity, true);
                }
                depot |= TryDepot(manager, area.Entity, reach, out berth, out _) && InFormation(orbit, berth);
            }
            return (Entity.Null, depot);
        }

        // Ships without a design are the size of the ships of old.
        internal static float Reach(EntityManager manager, Entity ship)
        {
            return manager.HasComponent<ShipDesign>(ship) ? manager.GetComponentData<ShipDesign>(ship).Reach : 0;
        }

        // Idle in the berth of the habitat that made the last payment.
        internal static bool Waiting(EntityManager manager, Entity ship)
        {
            return Waiting(manager, ship, Reach(manager, ship));
        }

        internal static bool Waiting(EntityManager manager, Entity ship, float reach)
        {
            var order = manager.GetComponentData<Collector>(ship);
            return order.Phase == CollectionPhase.Idle && InOrbit(manager, ship) &&
                TryBuyer(manager, order.LastSale.Buyer, reach, out var berth, out _) &&
                InFormation(manager.GetComponentData<Orbiter>(ship), berth);
        }

        // The snapshot of a body dates from the last step. It or a parent may have been disabled since.
        internal static bool InOrbit(EntityManager manager, Entity ship)
        {
            if (!TryBody(manager, ship, out var body))
            {
                return false;
            }
            var snapshot = manager.GetComponentData<Orbitable>(body);
            for (var depth = snapshot.Depth; depth > 0; depth--)
            {
                if (!TryBody(manager, body, out body))
                {
                    return false;
                }
            }
            return snapshot.Available;
        }

        private static bool TryBody(EntityManager manager, Entity orbiter, out Entity body)
        {
            body = manager.HasComponent<OrbiterPoint>(orbiter)
                ? manager.GetComponentData<OrbiterPoint>(orbiter).Body
                : Entity.Null;
            return manager.HasComponent<Orbitable>(body) && !manager.HasComponent<Disabled>(body);
        }

        internal static bool TryBuyer(EntityManager manager, Entity anchor, float reach, out Orbiter berth, out CargoBuyer buyer)
        {
            buyer = default;
            berth = default;
            if (!Online(manager, anchor, out var source) || !manager.HasComponent<CargoBuyer>(source.Station))
            {
                return false;
            }
            buyer = manager.GetComponentData<CargoBuyer>(source.Station);
            berth = buyer.Berth(manager.GetComponentData<Orbiter>(anchor), reach);
            return buyer.Price > 0;
        }

        internal static bool TryDepot(EntityManager manager, Entity anchor, float reach, out Orbiter berth, out FuelDepot depot)
        {
            berth = default;
            depot = default;
            if (!Online(manager, anchor, out var source) || !manager.HasComponent<FuelDepot>(source.Station))
            {
                return false;
            }
            depot = manager.GetComponentData<FuelDepot>(source.Station);
            berth = depot.Berth(manager.GetComponentData<Orbiter>(anchor), reach);
            return depot.FullTankSeconds > 0;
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
