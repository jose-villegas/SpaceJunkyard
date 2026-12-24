#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using Unity.Collections;
#endif
using Unity.Entities;

namespace SpaceJunkyard.World.Ships
{
    internal partial struct LedgerSystem
    {
        partial void SettleCredits(ref SystemState state);

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        // After launches, as a new game sets the balance and a credit changes it.
        partial void SettleCredits(ref SystemState state)
        {
            var waiting = state.GetEntityQuery(new EntityQueryBuilder(Allocator.Temp).WithAll<CashCredit>());
            if (waiting.IsEmpty)
            {
                return;
            }
            using var requests = waiting.ToEntityArray(Allocator.Temp);
            foreach (var request in requests)
            {
                var credit = state.EntityManager.GetComponentData<CashCredit>(request);
                if (!Recall(ref state, ref credit.Deal))
                {
                    var balance = state.GetEntityQuery(new EntityQueryBuilder(Allocator.Temp).WithAllRW<GameResources>());
                    balance.GetSingletonRW<GameResources>().ValueRW.Cash += credit.Amount;
                    Close(ref state, ref credit.Deal, Refusal.None);
                }
                state.EntityManager.DestroyEntity(request);
            }
        }
#endif
    }

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
    // Money lent by a cheat, or taken back. What is bought and sold in between stays bought and sold.
    internal struct CashCredit : IComponentData
    {
        public Deal Deal;
        public long Amount;

        internal static void Request(EntityManager manager, long amount)
        {
            manager.AddComponentData(manager.CreateEntity(), new CashCredit { Deal = Ledger.Ask(manager), Amount = amount });
        }
    }
#endif
}
