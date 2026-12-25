using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace SpaceJunkyard.World.Garbage
{
    // A pocket or berth another ship is bound for, or the spot where it is now.
    internal struct OccupiedPlace
    {
        private Entity _anchor;
        private bool _pocket;
        private Orbiter _orbit;
        private float _reach;

        internal static void Add(ref NativeList<OccupiedPlace> places, in Collector order, Orbiter orbit, in OrbitTransfer flight,
            float reach)
        {
            if (order.Target != Entity.Null)
            {
                var berth = order.VisitingDepot || order.Phase == CollectionPhase.FlyingToBuyer;
                places.Add(new OccupiedPlace { _anchor = order.Target, _pocket = !berth });
            }
            if (order.ReturnPocket != Entity.Null)
            {
                places.Add(new OccupiedPlace { _anchor = order.ReturnPocket, _pocket = true });
            }
            // One that waits for its burn is still in the way.
            if (flight.Remaining <= 0 || flight.Coasting)
            {
                places.Add(At(orbit, reach));
            }
        }

        // For one that appears at once: where this ship is bound for, and where it is now.
        internal static void AddNow(ref NativeList<OccupiedPlace> places, EntityManager manager, Entity ship)
        {
            var orbit = manager.GetComponentData<Orbiter>(ship);
            var reach = StationBerth.Reach(manager, ship);
            Add(ref places, manager.GetComponentData<Collector>(ship), orbit, manager.GetComponentData<OrbitTransfer>(ship), reach);
            places.Add(At(orbit, reach));
        }

        // The spot where a ship is now, wherever it is bound for.
        internal static OccupiedPlace At(Orbiter orbit, float reach)
        {
            return new OccupiedPlace { _orbit = orbit, _reach = math.max(StationBerth.SnugReach, reach) };
        }

        internal static OccupiedPlace Berth(Entity anchor)
        {
            return new OccupiedPlace { _anchor = anchor };
        }

        internal static bool IsFree(in NativeList<OccupiedPlace> places, Entity anchor, bool pocket, Orbiter orbit, float reach)
        {
            foreach (var place in places)
            {
                if (place._anchor == Entity.Null
                    ? orbit.Distance(place._orbit) < place._reach + math.max(StationBerth.SnugReach, reach)
                    : place._anchor == anchor && place._pocket == pocket)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
