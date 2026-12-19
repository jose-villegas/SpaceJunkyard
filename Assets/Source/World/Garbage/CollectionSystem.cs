using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage.Spawning;
using SpaceJunkyard.World.Spacing;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace SpaceJunkyard.World.Garbage
{
    [UpdateAfter(typeof(GarbageSpawnSystem))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct CollectionSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Collector>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (collector, request, flight, orbit, point) in SystemAPI.Query<RefRW<Collector>,
                         RefRW<CollectRequest>, RefRW<OrbitTransfer>, RefRO<Orbiter>, RefRO<OrbiterPoint>>())
            {
                ref var order = ref collector.ValueRW;
                if (request.ValueRO.Pending && order.Phase == CollectionPhase.Idle)
                {
                    order.Phase = CollectionPhase.Searching;
                }
                request.ValueRW.Pending = false;
                if (order.Phase == CollectionPhase.Searching)
                {
                    FindIntercept(ref state, ref order, ref flight.ValueRW, orbit.ValueRO, point.ValueRO.Body.Mass);
                }
                if (order.Target != Entity.Null)
                {
                    FollowOrder(ref state, ref order, flight.ValueRO, orbit.ValueRO);
                }
            }
        }

        private void FindIntercept(ref SystemState state, ref Collector order, ref OrbitTransfer flight,
            Orbiter ship, double mass)
        {
            if (!SystemAPI.HasBuffer<OrbitalAreaBufferEntry>(order.Body))
            {
                return;
            }
            var areas = SystemAPI.GetBufferLookup<OrbitalAreaBufferEntry>(true)[order.Body];
            var now = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;
            var earliest = double.MaxValue;
            foreach (var area in areas)
            {
                if (!Available(ref state, area.Entity))
                {
                    continue;
                }
                var candidate = OrbitTransfer.Plan(ship, Pocket(ref state, area.Entity), mass, order.BurnSeconds);
                var first = SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true)[area.Entity][0];
                var ready = math.max(candidate.Remaining, first.ReadyAt - now);
                if (ready < earliest)
                {
                    earliest = ready;
                    order.Target = area.Entity;
                    flight = candidate;
                }
            }
        }

        private bool Available(ref SystemState state, Entity anchor)
        {
            return SystemAPI.TryGetComponent<GarbageSpawnControl>(anchor, out var source) &&
                SystemAPI.HasComponent<LocalTransform>(source.Station) && !SystemAPI.HasComponent<Disabled>(source.Station) &&
                SystemAPI.GetComponent<GarbagePatch>(anchor).IsActive &&
                !SystemAPI.GetBufferLookup<GarbageInstanceEntry>(true)[anchor].IsEmpty;
        }

        private Orbiter Pocket(ref SystemState state, Entity anchor)
        {
            var orbit = SystemAPI.GetComponent<Orbiter>(anchor);
            var patch = SystemAPI.GetComponent<GarbagePatch>(anchor);
            return patch.PocketOrbit(orbit);
        }

        private void FollowOrder(ref SystemState state, ref Collector order, OrbitTransfer flight, Orbiter ship)
        {
            if (flight.Remaining > 0)
            {
                order.Phase = flight.Coasting ? CollectionPhase.WaitingForBurn : CollectionPhase.Transferring;
                return;
            }
            if (!Available(ref state, order.Target) || !InFormation(ship, Pocket(ref state, order.Target)))
            {
                order.Target = Entity.Null;
                order.Phase = CollectionPhase.Searching;
                return;
            }

            var pieces = SystemAPI.GetBuffer<GarbageInstanceEntry>(order.Target);
            var now = SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;
            if (order.Phase != CollectionPhase.Collecting)
            {
                order.PiecesLeft = SettledCount(pieces, now);
                if (order.PiecesLeft == 0)
                {
                    order.Phase = CollectionPhase.WaitingForDebris;
                    return;
                }
                order.Phase = CollectionPhase.Collecting;
                order.NextPickup = now;
            }
            CollectSettled(ref state, ref order, pieces, now);
        }

        private static int SettledCount(DynamicBuffer<GarbageInstanceEntry> pieces, double now)
        {
            // Releases are queued in buffer order and all cells on this patch drift for the same duration.
            var count = 0;
            while (count < pieces.Length && pieces[count].ReadyAt <= now)
            {
                count++;
            }
            return count;
        }

        private void CollectSettled(ref SystemState state, ref Collector order,
            DynamicBuffer<GarbageInstanceEntry> pieces, double now)
        {
            if (now < order.NextPickup)
            {
                return;
            }

            var commands = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);
            while (order.PiecesLeft > 0 && !pieces.IsEmpty && now >= order.NextPickup && pieces[0].ReadyAt <= now)
            {
                var piece = pieces[0].Entity;
                pieces.RemoveAt(0);
                order.PiecesLeft--;
                order.NextPickup += order.SecondsPerPiece;
                if (SystemAPI.Exists(piece))
                {
                    commands.DestroyEntity(piece);
                    order.Cash += order.Price;
                }
            }
            if (order.PiecesLeft == 0 || pieces.IsEmpty)
            {
                order.Phase = CollectionPhase.Idle;
                order.Target = Entity.Null;
            }
        }

        private static bool InFormation(Orbiter ship, Orbiter pocket)
        {
            return math.abs(ship.Radius - pocket.Radius) < 1e-5 &&
                math.cos(ship.CurrentAngle - pocket.CurrentAngle) > 1 - 1e-8;
        }
    }
}
