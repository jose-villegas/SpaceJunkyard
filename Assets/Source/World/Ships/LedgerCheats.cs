#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using Unity.Collections;
#endif
using Unity.Entities;

namespace SpaceJunkyard.World.Ships
{
    internal partial struct LedgerSystem
    {
        partial void FindCredits(ref SystemState state);
        partial void SettleCredits(ref SystemState state);

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        private EntityQuery _credits;
        private EntityQuery _balance;
        private EntityQuery _book;

        partial void FindCredits(ref SystemState state)
        {
            _credits = state.GetEntityQuery(new EntityQueryBuilder(Allocator.Temp).WithAll<CashCredit>());
            _balance = state.GetEntityQuery(new EntityQueryBuilder(Allocator.Temp).WithAllRW<GameResources>());
            _book = state.GetEntityQuery(new EntityQueryBuilder(Allocator.Temp).WithAllRW<Ledger>());
        }

        // After launches, as a new game sets the balance and a credit changes it.
        partial void SettleCredits(ref SystemState state)
        {
            if (_credits.IsEmpty)
            {
                return;
            }
            using var requests = _credits.ToEntityArray(Allocator.Temp);
            foreach (var request in requests)
            {
                var credit = state.EntityManager.GetComponentData<CashCredit>(request);
                if (!Recall(ref state, ref credit.Deal))
                {
                    _balance.GetSingletonRW<GameResources>().ValueRW.Cash += credit.Amount;
                    ref var book = ref _book.GetSingletonRW<Ledger>().ValueRW;
                    book.Lent += credit.Amount;
                    book.Cheated = true;
                    Close(ref state, ref credit.Deal, Refusal.None);
                }
                state.EntityManager.DestroyEntity(request);
            }
        }
#endif
    }

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
    internal static class CheatMark
    {
        // The game stops saving itself, so that its last honest state stays.
        internal static void Set(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadWrite<Ledger>());
            if (query.TryGetSingletonRW<Ledger>(out var ledger))
            {
                ledger.ValueRW.Cheated = true;
            }
        }
    }

    // Money lent by a cheat, or taken back. What is bought and sold in between stays bought and sold.
    internal struct CashCredit : IComponentData
    {
        public Deal Deal;
        public long Amount;

        internal static void Request(EntityManager manager, long amount)
        {
            manager.AddComponentData(manager.CreateEntity(), new CashCredit { Deal = Ledger.Ask(manager), Amount = amount });
        }

        // Whether the ledger has yet to settle one.
        internal static bool Pending(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(CashCredit));
            return !query.IsEmpty;
        }
    }
#endif
}
